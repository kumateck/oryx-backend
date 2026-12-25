namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for groups of companies, their dealings, rates, entries and published statements. Used by the
/// AddFinanceGroups migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceGroupSchema
{
    private static readonly string[] Kept =
    [
        "FinanceGroups", "FinanceGroupCompanies", "FinanceOwnershipChanges", "FinanceGroupRates", "FinanceGroupInflations", "FinanceGroupAccounts", "FinanceGroupAccountMatches",
        "FinanceDealings", "FinanceDealingParts", "FinanceDealingPostings", "FinanceGroupEntries", "FinanceGroupReports",
    ];

    public static readonly string Up = """
        -- Records of a group go only when a whole practice group is removed, in one transaction that names it.
        CREATE FUNCTION finance_group_keep() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE item jsonb := to_jsonb(OLD); owner uuid;
        BEGIN
            owner := CASE WHEN TG_TABLE_NAME = 'FinanceGroups' THEN (item ->> 'Id')::uuid
                WHEN TG_TABLE_NAME IN ('FinanceDealingParts', 'FinanceDealingPostings') THEN (SELECT "GroupId" FROM "FinanceDealings" WHERE "Id" = (item ->> 'DealingId')::uuid)
                ELSE (item ->> 'GroupId')::uuid END;
            IF owner IS NULL OR current_setting('oryx.finance_group_reset', true) IS DISTINCT FROM owner::text OR EXISTS (
                SELECT 1 FROM "FinanceGroupCompanies" member JOIN "FinanceCompanies" company ON company."Id" = member."CompanyId" WHERE member."GroupId" = owner AND company."Kind" <> 0) THEN
                RAISE EXCEPTION 'Records of a group are never deleted.' USING ERRCODE = 'FL001';
            END IF;
            RETURN OLD;
        END;
        $ledger$;

        CREATE FUNCTION finance_group_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE changes text[];
        BEGIN
            changes := CASE TG_TABLE_NAME
                WHEN 'FinanceGroups' THEN ARRAY['Name', 'Version', 'LastDealingNumber', 'LastEntryNumber']
                WHEN 'FinanceGroupAccounts' THEN ARRAY['Name', 'Place', 'Version', 'UpdatedAt', 'UpdatedById']
                WHEN 'FinanceGroupAccountMatches' THEN ARRAY['GroupAccountId', 'UpdatedAt', 'UpdatedById']
                WHEN 'FinanceGroupInflations' THEN ARRAY['VeryHigh', 'Reason', 'DecidedAt', 'DecidedById']
                ELSE ARRAY[]::text[] END;
            IF (to_jsonb(NEW) - changes) IS DISTINCT FROM (to_jsonb(OLD) - changes) THEN
                RAISE EXCEPTION 'This part of a group is fixed when it is created.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- One person enters, another approves, and then it never changes.
        CREATE FUNCTION finance_group_decision_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decided text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason'] || CASE TG_TABLE_NAME WHEN 'FinanceOwnershipChanges' THEN ARRAY['Cost', 'EntryId'] WHEN 'FinanceGroupEntries' THEN ARRAY['Number'] ELSE ARRAY[]::text[] END;
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 AND NOT (TG_TABLE_NAME = 'FinanceOwnershipChanges' AND NEW."Status" = 1 AND (to_jsonb(NEW) ->> 'Share')::numeric = 100 AND EXISTS (
                    SELECT 1 FROM "FinanceGroups" WHERE "Id" = NEW."GroupId" AND "ParentCompanyId" = (to_jsonb(NEW) ->> 'CompanyId')::uuid)) THEN
                    RAISE EXCEPTION 'This must wait for approval first.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."Status" NOT IN (1, 2) OR (to_jsonb(NEW) - decided) IS DISTINCT FROM (to_jsonb(OLD) - decided) THEN
                RAISE EXCEPTION 'This can only be approved or rejected, once.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL OR NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve this.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- 0 waits, 1 sent, 2 accepted, 3 disputed, 4 withdrawn, 5 cancelled.
        CREATE FUNCTION finance_dealing_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE steps text[] := ARRAY['Status', 'ApprovedAt', 'ApprovedById', 'AcceptedAt', 'AcceptedById', 'Remark', 'Answer', 'CancelCompanyId', 'CancelDate', 'CancelReason', 'CancelAskedById', 'CancelAcceptedById', 'Version'];
            posting text[] := ARRAY['ClaimLedger', 'DebtLedger', 'ClaimRateId', 'DebtRateId', 'CostAccountId'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."ApprovedById" IS NOT NULL THEN RAISE EXCEPTION 'A new dealing must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                IF (SELECT count(*) FROM "FinanceGroupCompanies" WHERE "GroupId" = NEW."GroupId" AND "CompanyId" IN (NEW."ClaimCompanyId", NEW."DebtCompanyId")) <> 2 THEN
                    RAISE EXCEPTION 'A dealing is between two companies of the same group.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF (to_jsonb(NEW) - steps - CASE WHEN OLD."Status" = 1 THEN posting ELSE ARRAY[]::text[] END) IS DISTINCT FROM (to_jsonb(OLD) - steps - CASE WHEN OLD."Status" = 1 THEN posting ELSE ARRAY[]::text[] END) THEN
                RAISE EXCEPTION 'A dealing cannot change. Withdraw it, or have both companies cancel it.' USING ERRCODE = 'FL001';
            END IF;
            IF OLD."Status" <> NEW."Status" AND NOT ((OLD."Status", NEW."Status") IN ((0, 1), (0, 4), (1, 2), (1, 3), (1, 4), (3, 1), (3, 4), (2, 5))) THEN
                RAISE EXCEPTION 'A dealing cannot go back to an earlier step.' USING ERRCODE = 'FL001';
            END IF;
            IF OLD."Status" = 0 AND NEW."Status" = 1 AND (NEW."ApprovedById" IS NULL OR NEW."ApprovedById" = NEW."CreatedById"
                AND finance_ledger_second_person(NEW."PreparedByCompanyId", 'approval.group-dealing', NEW."CreatedAt")) THEN
                RAISE EXCEPTION 'Another person must approve a dealing.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 AND OLD."Status" = 1 AND (NEW."AcceptedById" IS NULL OR NEW."AcceptedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must accept a dealing.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 5 AND OLD."Status" = 2 AND (NEW."CancelAskedById" IS NULL OR NEW."CancelAcceptedById" IS NULL OR NEW."CancelAskedById" = NEW."CancelAcceptedById") THEN
                RAISE EXCEPTION 'Both companies must agree to cancel a dealing, each through its own person.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_dealing_part_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE step integer := (SELECT "Status" FROM "FinanceDealings" WHERE "Id" = NEW."DealingId");
        BEGIN
            IF TG_OP = 'INSERT' AND step = 0 OR TG_OP = 'UPDATE' AND step = 1 AND (to_jsonb(NEW) - ARRAY['ClaimLedger', 'DebtLedger']) = (to_jsonb(OLD) - ARRAY['ClaimLedger', 'DebtLedger']) THEN RETURN NEW; END IF;
            RAISE EXCEPTION 'What a settlement takes is fixed when it is prepared.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        -- Runs when the transaction commits. Both books hold the dealing with the same amount, or neither does.
        CREATE FUNCTION finance_dealing_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE dealing record; sides integer; apart boolean;
        BEGIN
            SELECT * INTO dealing FROM "FinanceDealings" WHERE "Id" = NEW."Id";
            IF dealing."Id" IS NULL OR dealing."Status" NOT IN (2, 5) THEN RETURN NULL; END IF;
            SELECT count(DISTINCT posting."CompanyId") INTO sides FROM "FinanceDealingPostings" posting JOIN "FinanceEntries" entry ON entry."Id" = posting."EntryId" AND entry."Status" = 1 AND entry."CompanyId" = posting."CompanyId"
                WHERE posting."DealingId" = dealing."Id" AND posting."CompanyId" IN (dealing."ClaimCompanyId", dealing."DebtCompanyId");
            SELECT coalesce(sum(CASE WHEN line."Debit" > 0 THEN line."CurrencyAmount" ELSE -line."CurrencyAmount" END), 0) <> 0 INTO apart
                FROM "FinanceDealingPostings" posting JOIN "FinanceEntryLines" line ON line."EntryId" = posting."EntryId" JOIN "FinanceAccounts" account ON account."Id" = line."AccountId" AND account."Internal" IN (91, 92)
                WHERE posting."DealingId" = dealing."Id";
            IF sides <> 2 OR apart THEN RAISE EXCEPTION 'Both companies must record a dealing with the same amount.' USING ERRCODE = 'FL001'; END IF;
            IF dealing."Status" = 5 AND EXISTS (SELECT 1 FROM "FinanceDealingPostings" posting JOIN "FinanceEntries" entry ON entry."Id" = posting."EntryId" WHERE posting."DealingId" = dealing."Id" AND entry."ReversesEntryId" IS NULL
                AND NOT EXISTS (SELECT 1 FROM "FinanceEntries" undo WHERE undo."ReversesEntryId" = entry."Id" AND undo."Status" = 1)) THEN
                RAISE EXCEPTION 'A cancelled dealing must be taken back in both books.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceDealingParts" part JOIN "FinanceDealings" settled ON settled."Id" = part."SettlesId" WHERE part."DealingId" = dealing."Id" AND dealing."Status" = 2
                AND (settled."Status" <> 2 OR settled."Amount" < (SELECT sum(other."Amount") FROM "FinanceDealingParts" other JOIN "FinanceDealings" live ON live."Id" = other."DealingId" AND live."Status" = 2 WHERE other."SettlesId" = settled."Id"))) THEN
                RAISE EXCEPTION 'More would be settled than is owed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        -- The accounts for group companies move only with a dealing, so the two sides can never drift apart.
        CREATE FUNCTION finance_group_balance_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId" AND account."Internal" IN (91, 92) WHERE line."EntryId" = NEW."Id")
                AND NOT EXISTS (SELECT 1 FROM "FinanceDealingPostings" WHERE "EntryId" = NEW."Id") THEN
                RAISE EXCEPTION 'Balances between group companies change only by a dealing both companies agreed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE TRIGGER finance_dealing_guard BEFORE INSERT OR UPDATE ON "FinanceDealings" FOR EACH ROW EXECUTE FUNCTION finance_dealing_guard();
        CREATE TRIGGER finance_dealing_part_guard BEFORE INSERT OR UPDATE ON "FinanceDealingParts" FOR EACH ROW EXECUTE FUNCTION finance_dealing_part_guard();
        CREATE CONSTRAINT TRIGGER finance_dealing_check AFTER UPDATE ON "FinanceDealings" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_dealing_check();
        CREATE CONSTRAINT TRIGGER finance_entry_group_check AFTER UPDATE ON "FinanceEntries" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Status" = 1) EXECUTE FUNCTION finance_group_balance_check();

        """
        + string.Concat(new[] { "FinanceGroups", "FinanceGroupCompanies", "FinanceGroupInflations", "FinanceGroupAccounts", "FinanceGroupAccountMatches", "FinanceDealingPostings" }
            .Select(table => $"CREATE TRIGGER finance_group_fixed BEFORE UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_group_fixed();\n"))
        + string.Concat(new[] { "FinanceOwnershipChanges", "FinanceGroupRates", "FinanceGroupEntries", "FinanceGroupReports" }
            .Select(table => $"CREATE TRIGGER finance_group_decision_guard BEFORE INSERT OR UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_group_decision_guard();\n"))
        + string.Concat(Kept.Select(table => $"CREATE TRIGGER finance_group_delete BEFORE DELETE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_group_keep();\nCREATE TRIGGER finance_group_keep BEFORE TRUNCATE ON \"{table}\" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();\n"));

    /// <summary>Run after the new tables are dropped, which takes their triggers along.</summary>
    public const string Down = """
        DROP TRIGGER finance_entry_group_check ON "FinanceEntries";
        DROP FUNCTION finance_group_balance_check(); DROP FUNCTION finance_dealing_check(); DROP FUNCTION finance_dealing_part_guard(); DROP FUNCTION finance_dealing_guard();
        DROP FUNCTION finance_group_decision_guard(); DROP FUNCTION finance_group_fixed(); DROP FUNCTION finance_group_keep();
        """;
}
