namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for the asset register and the leases. Used by the AddFinanceAssetsAndLeases migration: change a rule with
/// a new migration, never by editing this text after release.
/// </summary>
public static class FinanceAssetSchema
{
    private static readonly string[] Kept = ["FinanceAssetRules", "FinanceAssetTerms", "FinanceAssetChanges", "FinanceAssetMoves", "FinanceAssetRuns", "FinanceAssetTaxYears", "FinanceAssetCounts", "FinanceAssets", "FinanceLeases", "FinanceLeaseTerms", "FinanceLeaseChanges", "FinanceLeaseMoves"];
    private static readonly string[] Fixed = ["FinanceAssetTerms", "FinanceAssetMoves", "FinanceLeaseTerms", "FinanceLeaseMoves"];
    private static readonly string[] Decided = ["FinanceAssetRules", "FinanceAssetChanges", "FinanceAssetRuns", "FinanceAssetTaxYears", "FinanceLeases", "FinanceLeaseChanges"];

    private static string Each(string[] tables, Func<string, string> text) => string.Join("\n", tables.Select(text));

    public static string Up => """
        CREATE FUNCTION finance_ledger_asset_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'Asset and lease records cannot change. Reverse the entry instead.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        -- 0 waiting, 1 approved, 2 rejected, 3 reversed. A lease has 1 active, 2 ended, 3 refused.
        CREATE FUNCTION finance_ledger_asset_decision_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE lease boolean; refused integer; may text[]; made jsonb; old_row jsonb;
        BEGIN
            lease := TG_TABLE_NAME = 'FinanceLeases';
            refused := CASE WHEN lease THEN 3 ELSE 2 END;
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."DecidedById" IS NOT NULL THEN
                    RAISE EXCEPTION 'A new request about an asset or a lease must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            made := to_jsonb(NEW); old_row := to_jsonb(OLD);
            IF OLD."Status" = 0 THEN
                may := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason', 'EntryId', 'Before', 'BeforeTermsId', 'BeforeAssetTermsId', 'AfterTermsId'];
                IF lease THEN may := may || ARRAY['TermsId', 'AssetId']; END IF;
                -- Rules that waited past their day count from the day they are approved.
                IF TG_TABLE_NAME = 'FinanceAssetRules' AND NEW."Status" = 1 THEN may := may || ARRAY['FromDate']; END IF;
                IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                    RAISE EXCEPTION 'Another person must approve a request about an asset or a lease.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Status" = refused AND (NEW."DecidedById" IS NULL OR coalesce(btrim(NEW."DecisionReason"), '') = '') THEN
                    RAISE EXCEPTION 'A rejection needs a person and a reason.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Status" NOT IN (0, 1, refused) THEN
                    RAISE EXCEPTION 'A request waits, is approved or is rejected.' USING ERRCODE = 'FL001';
                END IF;
            ELSIF lease THEN
                may := ARRAY['Status', 'TermsId', 'EndsOn', 'EndedOn'];
                IF OLD."Status" = 3 AND current_setting('oryx.finance_reset', true) IS DISTINCT FROM OLD."CompanyId"::text THEN RAISE EXCEPTION 'A refused lease cannot change.' USING ERRCODE = 'FL001'; END IF;
            ELSE
                may := ARRAY['Status'];
                IF OLD."Status" <> 1 OR NEW."Status" NOT IN (1, 3) OR (NEW."Status" = 3 AND NOT EXISTS (
                    SELECT 1 FROM "FinanceEntries" WHERE "ReversesEntryId" = (made ->> 'EntryId')::uuid AND "Status" = 1)) THEN
                    RAISE EXCEPTION 'A decided request cannot change. Only reversing its entry undoes it.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            IF (made - may) IS DISTINCT FROM (old_row - may) THEN
                RAISE EXCEPTION 'What a request about an asset or a lease says cannot change. Reject it and make another.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_asset_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."Id", NEW."CompanyId", NEW."Number", NEW."Kind", NEW."CreatedById") IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."Number", OLD."Kind", OLD."CreatedById")
                OR (NEW."LeaseId" IS DISTINCT FROM OLD."LeaseId") THEN
                RAISE EXCEPTION 'The number and the kind of an asset are fixed when it is registered.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_asset_tax_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                IF OLD."Year" IS NOT NULL AND current_setting('oryx.finance_reset', true) IS DISTINCT FROM OLD."CompanyId"::text THEN
                    RAISE EXCEPTION 'An approved tax year used this amount, so it stays.' USING ERRCODE = 'FL001';
                END IF;
                RETURN OLD;
            END IF;
            IF (to_jsonb(NEW) - 'Year') IS DISTINCT FROM (to_jsonb(OLD) - 'Year') OR OLD."Year" IS NOT NULL THEN
                RAISE EXCEPTION 'An amount in the tax book cannot change.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_asset_count_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE count_row record;
        BEGIN
            IF TG_TABLE_NAME = 'FinanceAssetCounts' THEN
                IF OLD."Status" <> 0 THEN RAISE EXCEPTION 'An approved count cannot change.' USING ERRCODE = 'FL001'; END IF;
                IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById"
                    OR EXISTS (SELECT 1 FROM "FinanceAssetCountLines" WHERE "CountId" = NEW."Id" AND ("CountedById" IS NULL OR "CountedById" = NEW."DecidedById"))) THEN
                    RAISE EXCEPTION 'Someone who did not count must approve a finished count.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            SELECT * INTO count_row FROM "FinanceAssetCounts" WHERE "Id" = (CASE WHEN TG_OP = 'DELETE' THEN OLD."CountId" ELSE NEW."CountId" END) FOR SHARE;
            IF TG_OP = 'DELETE' THEN
                IF current_setting('oryx.finance_reset', true) IS DISTINCT FROM count_row."CompanyId"::text THEN
                    RAISE EXCEPTION 'Finance ledger records are never deleted.' USING ERRCODE = 'FL001';
                END IF;
                RETURN OLD;
            END IF;
            IF count_row."Status" <> 0 THEN RAISE EXCEPTION 'An approved count cannot change.' USING ERRCODE = 'FL001'; END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_asset_role_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF EXISTS (SELECT 1 FROM "FinanceEntryLines" line WHERE line."AccountId" = OLD."Id" AND (
                EXISTS (SELECT 1 FROM "FinanceAssetMoves" move WHERE move."EntryId" = line."EntryId") OR EXISTS (SELECT 1 FROM "FinanceLeaseMoves" move WHERE move."EntryId" = line."EntryId"))) THEN
                RAISE EXCEPTION 'The asset register and the leases stand behind this account, so it keeps its use.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the entry and all its moves are in.
        CREATE FUNCTION finance_ledger_asset_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry record; made jsonb; asset_id uuid; fact integer; explained boolean;
        BEGIN
            made := to_jsonb(NEW);
            IF TG_TABLE_NAME = 'FinanceEntries' THEN
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (made ->> 'Id')::uuid;
            ELSE
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (made ->> 'EntryId')::uuid;
            END IF;
            -- A reset in this transaction may have removed it again.
            IF entry."Id" IS NULL THEN RETURN NULL; END IF;
            IF TG_TABLE_NAME <> 'FinanceEntries' THEN
                asset_id := (made ->> 'AssetId')::uuid;
                IF entry."Status" <> 1 OR entry."CompanyId" <> (made ->> 'CompanyId')::uuid
                    OR (asset_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceAssets" WHERE "Id" = asset_id AND "CompanyId" = entry."CompanyId"))
                    OR (asset_id IS NULL AND NOT EXISTS (SELECT 1 FROM "FinanceLeases" WHERE "Id" = (made ->> 'LeaseId')::uuid AND "CompanyId" = entry."CompanyId")) THEN
                    RAISE EXCEPTION 'Moves belong to a posted entry and to an asset or a lease of the same company.' USING ERRCODE = 'FL001';
                END IF;
                IF asset_id IS NOT NULL AND EXISTS (
                    SELECT 1 FROM (SELECT sum(sum(move."Cost")) OVER (ORDER BY day."Date") AS cost, sum(sum(move."Depreciation")) OVER (ORDER BY day."Date") AS depreciation
                        FROM "FinanceAssetMoves" move JOIN "FinanceEntries" day ON day."Id" = move."EntryId" WHERE move."AssetId" = asset_id GROUP BY day."Date") history
                    WHERE cost < 0 OR depreciation < 0 OR depreciation > cost) THEN
                    RAISE EXCEPTION 'An asset would be worth less than nothing.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            explained := EXISTS (SELECT 1 FROM "FinanceAssetMoves" WHERE "EntryId" = entry."Id") OR EXISTS (SELECT 1 FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."Id");
            SELECT "Type" INTO fact FROM "FinanceEvents" WHERE "Id" = entry."EventId";
            IF fact BETWEEN 80 AND 88 AND NOT explained THEN
                RAISE EXCEPTION 'An entry about an asset or a lease needs its register rows.' USING ERRCODE = 'FL001';
            END IF;
            -- 55 cost, 56 depreciation, 57 intangible, 58 right of use, 59 lease debt, 60 reserve. Kinds: 0 tangible, 1 intangible, 2 right of use.
            IF explained AND EXISTS (
                SELECT 1 FROM (
                    SELECT CASE asset."Kind" WHEN 0 THEN 55 WHEN 1 THEN 57 ELSE 58 END AS use, move."Cost" - CASE WHEN asset."Kind" = 0 THEN 0 ELSE move."Depreciation" END AS amount
                        FROM "FinanceAssetMoves" move JOIN "FinanceAssets" asset ON asset."Id" = move."AssetId" WHERE move."EntryId" = entry."Id"
                    UNION ALL SELECT 56, -move."Depreciation" FROM "FinanceAssetMoves" move JOIN "FinanceAssets" asset ON asset."Id" = move."AssetId" WHERE move."EntryId" = entry."Id" AND asset."Kind" = 0
                    UNION ALL SELECT 60, -"Reserve" FROM "FinanceAssetMoves" WHERE "EntryId" = entry."Id"
                    UNION ALL SELECT 59, -"Value" FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."Id"
                    UNION ALL SELECT account."Role", line."Credit" - line."Debit" FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                        WHERE line."EntryId" = entry."Id" AND account."Role" BETWEEN 55 AND 60) both_sides
                GROUP BY use HAVING sum(amount) <> 0) THEN
                RAISE EXCEPTION 'The assets and leases of an entry must add up to its lines on their accounts.' USING ERRCODE = 'FL001';
            END IF;
            IF entry."ReversesEntryId" IS NOT NULL AND (EXISTS (
                (SELECT "AssetId", "Cost", "Depreciation", "Reserve", "Units", "TermsId" FROM "FinanceAssetMoves" WHERE "EntryId" = entry."Id"
                 EXCEPT SELECT "AssetId", -"Cost", -"Depreciation", -"Reserve", -"Units", "TermsId" FROM "FinanceAssetMoves" WHERE "EntryId" = entry."ReversesEntryId")
                UNION ALL
                (SELECT "AssetId", -"Cost", -"Depreciation", -"Reserve", -"Units", "TermsId" FROM "FinanceAssetMoves" WHERE "EntryId" = entry."ReversesEntryId"
                 EXCEPT SELECT "AssetId", "Cost", "Depreciation", "Reserve", "Units", "TermsId" FROM "FinanceAssetMoves" WHERE "EntryId" = entry."Id")) OR EXISTS (
                (SELECT "LeaseId", "Amount", "Value", "PaidAmount", "TermsId" FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."Id"
                 EXCEPT SELECT "LeaseId", -"Amount", -"Value", -"PaidAmount", "TermsId" FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."ReversesEntryId")
                UNION ALL
                (SELECT "LeaseId", -"Amount", -"Value", -"PaidAmount", "TermsId" FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."ReversesEntryId"
                 EXCEPT SELECT "LeaseId", "Amount", "Value", "PaidAmount", "TermsId" FROM "FinanceLeaseMoves" WHERE "EntryId" = entry."Id"))) THEN
                RAISE EXCEPTION 'A reversal gives every asset and lease back exactly what the entry changed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        """ + Each(Kept, table => $"""
        CREATE TRIGGER finance_asset_delete BEFORE DELETE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_asset_keep BEFORE TRUNCATE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """) + "\n" + Each(Fixed, table => $"""CREATE TRIGGER finance_asset_fixed BEFORE UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_fixed();""")
        + "\n" + Each(Decided, table => $"""CREATE TRIGGER finance_asset_decision BEFORE INSERT OR UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_decision_guard();""") + """

        CREATE TRIGGER finance_asset_guard BEFORE UPDATE ON "FinanceAssets" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_guard();
        CREATE TRIGGER finance_asset_tax_guard BEFORE UPDATE OR DELETE ON "FinanceAssetTaxItems" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_tax_guard();
        CREATE TRIGGER finance_asset_tax_keep BEFORE TRUNCATE ON "FinanceAssetTaxItems" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_asset_count_guard BEFORE UPDATE ON "FinanceAssetCounts" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_count_guard();
        CREATE TRIGGER finance_asset_count_line_guard BEFORE INSERT OR UPDATE OR DELETE ON "FinanceAssetCountLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_count_guard();
        CREATE TRIGGER finance_asset_count_line_keep BEFORE TRUNCATE ON "FinanceAssetCountLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_account_asset_role BEFORE UPDATE ON "FinanceAccounts" FOR EACH ROW
            WHEN (OLD."Role" BETWEEN 55 AND 60 AND NEW."Role" IS DISTINCT FROM OLD."Role") EXECUTE FUNCTION finance_ledger_asset_role_guard();
        CREATE CONSTRAINT TRIGGER finance_asset_move_check AFTER INSERT ON "FinanceAssetMoves" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_check();
        CREATE CONSTRAINT TRIGGER finance_lease_move_check AFTER INSERT ON "FinanceLeaseMoves" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_asset_check();
        CREATE CONSTRAINT TRIGGER finance_entry_asset_check AFTER UPDATE ON "FinanceEntries" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW."Status" = 1) EXECUTE FUNCTION finance_ledger_asset_check();
        """;

    /// <summary>Run before the new tables are dropped. Each function takes its triggers with it.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_asset_check() CASCADE;
        DROP FUNCTION finance_ledger_asset_role_guard() CASCADE;
        DROP FUNCTION finance_ledger_asset_count_guard() CASCADE;
        DROP FUNCTION finance_ledger_asset_tax_guard() CASCADE;
        DROP FUNCTION finance_ledger_asset_guard() CASCADE;
        DROP FUNCTION finance_ledger_asset_decision_guard() CASCADE;
        DROP FUNCTION finance_ledger_asset_fixed() CASCADE;
        """;
}
