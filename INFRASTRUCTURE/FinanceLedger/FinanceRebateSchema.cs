namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for supplier rebates. Used by the AddFinanceRebates migration: change a rule with a new migration, never by
/// editing this text after release.
/// </summary>
public static class FinanceRebateSchema
{
    public const string Up = """
        CREATE FUNCTION finance_ledger_rebate_agreement_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decision text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']; ending text[] := ARRAY['EndedOn', 'EndReason', 'EndedAt', 'EndedById'];
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceParties" WHERE "Id" = NEW."PartyId" AND "CompanyId" = NEW."CompanyId") THEN
                RAISE EXCEPTION 'An agreement names a supplier of its own company.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."EndedOn" IS NOT NULL THEN RAISE EXCEPTION 'A new rebate agreement must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" = 0 THEN
                IF (to_jsonb(NEW) - decision) IS DISTINCT FROM (to_jsonb(OLD) - decision) THEN
                    RAISE EXCEPTION 'A rebate agreement cannot change. Reject it and enter it again.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Status" = 1 THEN
                    IF NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById" AND finance_ledger_second_person(NEW."CompanyId", 'approval.rebate-agreement', NEW."CreatedAt") THEN
                        RAISE EXCEPTION 'Another person must approve a rebate agreement.' USING ERRCODE = 'FL001';
                    END IF;
                    IF EXISTS (SELECT 1 FROM "FinanceRebateAgreements" other WHERE other."CompanyId" = NEW."CompanyId" AND other."PartyId" = NEW."PartyId" AND other."Id" <> NEW."Id" AND other."Status" = 1
                            AND coalesce(other."EndedOn", other."EndDate") >= other."StartDate" AND other."StartDate" <= NEW."EndDate" AND NEW."StartDate" <= coalesce(other."EndedOn", other."EndDate")
                            AND (other."Items" = '[]'::jsonb OR NEW."Items" = '[]'::jsonb OR EXISTS (
                                SELECT 1 FROM jsonb_array_elements(other."Items") theirs JOIN jsonb_array_elements(NEW."Items") ours ON theirs ->> 'key' = ours ->> 'key'))) THEN
                        RAISE EXCEPTION 'Another agreement already covers some of these items on some of these days. The same purchase cannot bring two rebates.' USING ERRCODE = 'FL001';
                    END IF;
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 1 OR OLD."EndedOn" IS NOT NULL OR (to_jsonb(NEW) - ending) IS DISTINCT FROM (to_jsonb(OLD) - ending)
                OR NEW."EndedOn" IS NULL OR NEW."EndedOn" >= NEW."EndDate" OR NEW."EndedById" IS NULL OR coalesce(btrim(NEW."EndReason"), '') = '' THEN
                RAISE EXCEPTION 'A decided rebate agreement can only be ended early, once and with a reason.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_rebate_change_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decision text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A change of a rebate must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                IF NOT EXISTS (SELECT 1 FROM "FinanceRebateAgreements" WHERE "Id" = NEW."AgreementId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 1)
                    OR NEW."ClaimId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceRebateClaims" WHERE "Id" = NEW."ClaimId" AND "AgreementId" = NEW."AgreementId") THEN
                    RAISE EXCEPTION 'A change belongs to an approved agreement and to one of its claims.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - decision) IS DISTINCT FROM (to_jsonb(OLD) - decision) THEN
                RAISE EXCEPTION 'A change of a rebate stays as it was prepared and decided.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById"
                AND finance_ledger_second_person(NEW."CompanyId", CASE NEW."Kind" WHEN 0 THEN 'approval.rebate-accrual' ELSE 'approval.rebate-difference' END, NEW."CreatedAt")) THEN
                RAISE EXCEPTION 'Another person must approve a change of a rebate.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_rebate_document_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'UPDATE' THEN RAISE EXCEPTION 'A claim or a credit cannot change. Reverse its entry instead.' USING ERRCODE = 'FL001'; END IF;
            IF TG_TABLE_NAME = 'FinanceRebateClaims' THEN
                IF NOT EXISTS (SELECT 1 FROM "FinanceRebateAgreements" WHERE "Id" = NEW."AgreementId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 1) THEN
                    RAISE EXCEPTION 'A claim belongs to an approved agreement of its own company.' USING ERRCODE = 'FL001';
                END IF;
            ELSIF NOT EXISTS (SELECT 1 FROM "FinanceRebateClaims" WHERE "Id" = NEW."ClaimId" AND "CompanyId" = NEW."CompanyId") THEN
                RAISE EXCEPTION 'A credit belongs to a claim of its own company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_rebate_agreement_guard BEFORE INSERT OR UPDATE ON "FinanceRebateAgreements" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rebate_agreement_guard();
        CREATE TRIGGER finance_rebate_change_guard BEFORE INSERT OR UPDATE ON "FinanceRebateChanges" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rebate_change_guard();
        CREATE TRIGGER finance_rebate_claim_guard BEFORE INSERT OR UPDATE ON "FinanceRebateClaims" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rebate_document_guard();
        CREATE TRIGGER finance_rebate_credit_guard BEFORE INSERT OR UPDATE ON "FinanceRebateCredits" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rebate_document_guard();
        CREATE TRIGGER finance_rebate_agreement_delete BEFORE DELETE ON "FinanceRebateAgreements" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_rebate_change_delete BEFORE DELETE ON "FinanceRebateChanges" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_rebate_claim_delete BEFORE DELETE ON "FinanceRebateClaims" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_rebate_credit_delete BEFORE DELETE ON "FinanceRebateCredits" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_rebate_agreement_keep BEFORE TRUNCATE ON "FinanceRebateAgreements" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rebate_change_keep BEFORE TRUNCATE ON "FinanceRebateChanges" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rebate_claim_keep BEFORE TRUNCATE ON "FinanceRebateClaims" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rebate_credit_keep BEFORE TRUNCATE ON "FinanceRebateCredits" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run after the tables are dropped, which drops their triggers.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_rebate_agreement_guard();
        DROP FUNCTION finance_ledger_rebate_change_guard();
        DROP FUNCTION finance_ledger_rebate_document_guard();
        """;
}
