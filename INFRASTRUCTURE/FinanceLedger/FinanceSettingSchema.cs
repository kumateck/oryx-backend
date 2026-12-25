namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for the settings of a company, and the one question every rule about two people asks. Used by the
/// AddFinanceSettings migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceSettingSchema
{
    private const string Same = "NEW.\"DecidedById\" = NEW.\"CreatedById\"";
    private const string Signed = "\"PeriodId\" = NEW.\"PeriodId\" AND \"Round\" = NEW.\"Round\" AND \"CreatedById\" = NEW.\"CreatedById\"";

    private static string Asked(string document, string moment = "NEW.\"CreatedAt\"") => $"finance_ledger_second_person(NEW.\"CompanyId\", 'approval.{document}', {moment})";

    /// <summary>The rules that compared two people without asking the settings: the function, the text in it and the text that replaces it.</summary>
    private static readonly (string Function, string Old, string New)[] Rules =
    [
        ("finance_ledger_entry_guard", Same, $"({Same} AND {Asked("entry")})"),
        ("finance_ledger_rate_guard", Same, $"({Same} AND {Asked("rate")})"),
        ("finance_ledger_rule_guard", Same, $"({Same} AND {Asked("posting-rule")})"),
        ("finance_ledger_production_rate_guard", Same, $"({Same} AND {Asked("production-rate")})"),
        ("finance_ledger_reopening_guard", Same, $"({Same} AND {Asked("reopening")})"),
        ("finance_ledger_closing_guard", Signed, $"{Signed} AND {Asked("close")}"),
    ];

    private static string Change(string function, string old, string next) => $"""
        DO $change$
        DECLARE body text := pg_get_functiondef('{function}()'::regprocedure);
        BEGIN
            IF length(body) - length(replace(body, $a${old}$a$, '')) <> length($a${old}$a$) THEN
                RAISE EXCEPTION '{function} is not as this migration expects.';
            END IF;
            EXECUTE replace(body, $a${old}$a$, $a${next}$a$);
        END;
        $change$;

        """;

    public static readonly string Up = """
        -- The setting that counted when the document was made. Without an approved change the answer is yes.
        CREATE FUNCTION finance_ledger_second_person(company uuid, setting text, moment timestamptz) RETURNS boolean LANGUAGE sql STABLE AS $ledger$
            SELECT coalesce((SELECT "Value" <> 'off' FROM "FinanceSettingChanges" WHERE "CompanyId" = company AND "Key" = setting AND "Status" = 1 AND "DecidedAt" <= moment
                ORDER BY "DecidedAt" DESC LIMIT 1), true);
        $ledger$;

        CREATE FUNCTION finance_ledger_setting_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'DELETE' THEN
                RAISE EXCEPTION 'The history of a setting stays.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR btrim(NEW."Reason") = '' THEN
                    RAISE EXCEPTION 'A change of a setting has a reason and waits for another person.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Key" IN ('approval.payment-run', 'approval.bank-account', 'approval.party-bank-detail') THEN
                    RAISE EXCEPTION 'Bank payments and bank details always need two people.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) THEN
                RAISE EXCEPTION 'A change of a setting can only be approved or rejected, once.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL OR NEW."Status" NOT IN (1, 2) OR NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve a change of a setting.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_setting_guard BEFORE INSERT OR UPDATE OR DELETE ON "FinanceSettingChanges" FOR EACH ROW EXECUTE FUNCTION finance_ledger_setting_guard();
        CREATE TRIGGER finance_setting_keep BEFORE TRUNCATE ON "FinanceSettingChanges" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();

        """ + string.Concat(Rules.Select(rule => Change(rule.Function, rule.Old, rule.New)));

    /// <summary>Run before the table is dropped.</summary>
    public static readonly string Down = string.Concat(Rules.Select(rule => Change(rule.Function, rule.New, rule.Old))) + """
        DROP TRIGGER finance_setting_guard ON "FinanceSettingChanges";
        DROP TRIGGER finance_setting_keep ON "FinanceSettingChanges";
        DROP FUNCTION finance_ledger_setting_guard();
        DROP FUNCTION finance_ledger_second_person(uuid, text, timestamptz);
        """;
}
