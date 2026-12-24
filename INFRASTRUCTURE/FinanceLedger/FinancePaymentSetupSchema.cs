namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for what a company chooses about its payments, and for receipts and transfers that wait for a second person. Used by
/// the AddFinancePaymentSetup migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinancePaymentSetupSchema
{
    private const string Decision = "'Status', 'DecidedAt', 'DecidedById', 'DecisionReason'", File = "'FileFormat', 'FileHash', 'FileMadeAt', 'FileMadeById'";
    private static readonly string[] Tables = ["FinancePaymentSettings", "FinancePaymentFileSetups", "FinanceMoneyRequests"];

    public static string Up => """
        -- What counts for a company: its newest approved settings, or nothing, which means the defaults.
        CREATE FUNCTION finance_ledger_payment_settings(company uuid) RETURNS "FinancePaymentSettings" LANGUAGE sql STABLE AS $ledger$
            SELECT * FROM "FinancePaymentSettings" WHERE "CompanyId" = company AND "Status" = 1 ORDER BY "DecidedAt" DESC LIMIT 1;
        $ledger$;

        CREATE FUNCTION finance_ledger_run_file_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF OLD."FileMadeAt" IS NOT NULL THEN RAISE EXCEPTION 'The payment file of a run is made once.' USING ERRCODE = 'FL001'; END IF;
            IF NEW."FileSetupId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinancePaymentFileSetups" setup WHERE setup."Id" = NEW."FileSetupId" AND setup."BankAccountId" = NEW."BankAccountId" AND setup."Status" = 1 AND setup."Format" = NEW."FileFormat") THEN
                RAISE EXCEPTION 'A payment file follows an approved set-up of its own bank account.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_file_setup_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceBankAccounts" WHERE "Id" = NEW."BankAccountId" AND "CompanyId" = NEW."CompanyId") THEN
                RAISE EXCEPTION 'A file set-up belongs to a bank account of its own company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_confirm_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT coalesce((finance_ledger_payment_settings(NEW."CompanyId"))."ApproverMayConfirm", true) AND EXISTS (SELECT 1 FROM "FinancePaymentRuns" WHERE "Id" = NEW."RunId" AND "DecidedById" = NEW."PaidById") THEN
                RAISE EXCEPTION 'Another person than the approver must confirm this payment.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- These run when the transaction commits, once the record and its approval are both in.
        CREATE FUNCTION finance_ledger_receipt_approved() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF coalesce((finance_ledger_payment_settings(NEW."CompanyId"))."ReceiptsNeedApproval", false) AND NOT EXISTS (SELECT 1 FROM "FinanceMoneyRequests" asked WHERE asked."CompanyId" = NEW."CompanyId" AND asked."RequestId" = NEW."RequestId"
                AND asked."Kind" = 0 AND asked."Status" = 1 AND asked."BankAccountId" = NEW."BankAccountId" AND asked."PartyId" = NEW."PartyId" AND asked."Date" = NEW."Date" AND asked."Amount" = NEW."Amount") THEN
                RAISE EXCEPTION 'Another person must approve a receipt of this company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_transfer_approved() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF coalesce((finance_ledger_payment_settings(NEW."CompanyId"))."TransfersNeedApproval", false) AND NOT EXISTS (SELECT 1 FROM "FinanceMoneyRequests" asked WHERE asked."CompanyId" = NEW."CompanyId"
                AND NEW."SourceKey" = 'transfer:' || asked."RequestId" || CASE WHEN NEW."Type" = 63 THEN ':sent' ELSE ':received' END AND asked."Kind" = 1 AND asked."Status" = 1
                AND NEW."BankAccountId" = CASE WHEN NEW."Type" = 63 THEN asked."BankAccountId" ELSE asked."ToBankAccountId" END
                AND (NEW."Amounts" -> 0 ->> 'amount')::numeric = CASE WHEN NEW."Type" = 63 THEN asked."Amount" ELSE asked."ReceivedAmount" END) THEN
                RAISE EXCEPTION 'Another person must approve a transfer of this company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_money_request_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NEW."Status" <> 1 THEN RETURN NULL; END IF;
            IF NEW."Kind" = 0 AND NOT EXISTS (SELECT 1 FROM "FinanceReceipts" WHERE "CompanyId" = NEW."CompanyId" AND "RequestId" = NEW."RequestId")
                OR NEW."Kind" = 1 AND NOT EXISTS (SELECT 1 FROM "FinanceEvents" WHERE "CompanyId" = NEW."CompanyId" AND "Status" = 1 AND "SourceKey" = 'transfer:' || NEW."RequestId" || ':received') THEN
                RAISE EXCEPTION 'What is approved is posted in the same step.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        """ + string.Concat(Tables.Select(Guards)) + RunFixed($"{File}, 'FileSetupId'") + """
        CREATE TRIGGER finance_paymentruns_file BEFORE UPDATE ON "FinancePaymentRuns" FOR EACH ROW WHEN ((NEW."FileFormat", NEW."FileHash", NEW."FileMadeAt", NEW."FileMadeById", NEW."FileSetupId")
            IS DISTINCT FROM (OLD."FileFormat", OLD."FileHash", OLD."FileMadeAt", OLD."FileMadeById", OLD."FileSetupId")) EXECUTE FUNCTION finance_ledger_run_file_guard();
        CREATE TRIGGER finance_paymentfilesetups_bank BEFORE INSERT ON "FinancePaymentFileSetups" FOR EACH ROW EXECUTE FUNCTION finance_ledger_file_setup_guard();
        CREATE TRIGGER finance_payments_confirm BEFORE UPDATE ON "FinancePayments" FOR EACH ROW WHEN (NEW."Status" = 4 AND OLD."Status" <> 4) EXECUTE FUNCTION finance_ledger_confirm_guard();
        CREATE CONSTRAINT TRIGGER finance_receipt_approved AFTER INSERT ON "FinanceReceipts" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_receipt_approved();
        CREATE CONSTRAINT TRIGGER finance_transfer_approved AFTER INSERT ON "FinanceEvents" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Type" IN (63, 64)) EXECUTE FUNCTION finance_ledger_transfer_approved();
        CREATE CONSTRAINT TRIGGER finance_money_request_check AFTER UPDATE ON "FinanceMoneyRequests" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_money_request_check();
        """;

    private static string Guards(string table)
    {
        var name = $"finance_{table.ToLowerInvariant()["finance".Length..]}";
        return $"""
            CREATE TRIGGER {name}_fixed BEFORE UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_fixed({Decision});
            CREATE TRIGGER {name}_people BEFORE INSERT OR UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_two_people();
            CREATE TRIGGER {name}_delete BEFORE DELETE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
            CREATE TRIGGER {name}_keep BEFORE TRUNCATE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();

            """;
    }

    /// <summary>A run also remembers the set-up its file was made with.</summary>
    private static string RunFixed(string file) => $"""
        DROP TRIGGER finance_paymentruns_fixed ON "FinancePaymentRuns";
        CREATE TRIGGER finance_paymentruns_fixed BEFORE UPDATE ON "FinancePaymentRuns" FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_fixed({Decision}, {file});

        """;

    /// <summary>Run before the new tables and the new column are dropped. Dropping a function drops the triggers that use it.</summary>
    public static string Down => RunFixed(File) + """
        DROP FUNCTION finance_ledger_run_file_guard() CASCADE;
        DROP FUNCTION finance_ledger_file_setup_guard() CASCADE;
        DROP FUNCTION finance_ledger_confirm_guard() CASCADE;
        DROP FUNCTION finance_ledger_receipt_approved() CASCADE;
        DROP FUNCTION finance_ledger_transfer_approved() CASCADE;
        DROP FUNCTION finance_ledger_money_request_check() CASCADE;
        DROP FUNCTION finance_ledger_payment_settings(uuid) CASCADE;
        """;
}
