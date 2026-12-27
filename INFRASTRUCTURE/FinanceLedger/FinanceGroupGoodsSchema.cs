namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for the links between received batches and goods bought from the group. Used by the AddFinanceGroupGoods
/// migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceGroupGoodsSchema
{
    public const string Up = """
        CREATE FUNCTION finance_group_goods_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."UndoneAt" IS NOT NULL OR NOT EXISTS (SELECT 1 FROM "FinanceLots" WHERE "Id" = NEW."LotId" AND "CompanyId" = NEW."CompanyId" AND "Key" LIKE 'group:%') THEN
                    RAISE EXCEPTION 'A received batch is linked to goods the same company bought from its group.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."UndoneAt" IS NOT NULL OR (to_jsonb(NEW) - ARRAY['UndoneAt', 'UndoneFromDate', 'UndoneById', 'UndoReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['UndoneAt', 'UndoneFromDate', 'UndoneById', 'UndoReason'])
                OR NEW."UndoneAt" IS NULL OR NEW."UndoneById" IS NULL OR coalesce(btrim(NEW."UndoReason"), '') = '' THEN
                RAISE EXCEPTION 'A link can only be undone, once, by a person with a reason.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_group_goods_guard BEFORE INSERT OR UPDATE ON "FinanceGroupGoodsLinks" FOR EACH ROW EXECUTE FUNCTION finance_group_goods_guard();
        CREATE TRIGGER finance_group_goods_delete BEFORE DELETE ON "FinanceGroupGoodsLinks" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_group_goods_keep BEFORE TRUNCATE ON "FinanceGroupGoodsLinks" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run after the table is dropped, which takes its triggers along.</summary>
    public const string Down = "DROP FUNCTION finance_group_goods_guard();";
}
