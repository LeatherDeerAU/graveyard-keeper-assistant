using System.Collections.Generic;

// Explicit game exceptions belong to data, not the recursive planner.
public static class KeeperRules
{
    public sealed class AcquisitionRule
    {
        public string itemId, hint; public bool gatherByDefault, allowExplicitRecipe = true;
    }
    public static readonly Dictionary<string, AcquisitionRule> Acquisition = new Dictionary<string, AcquisitionRule> {
        { "honey", new AcquisitionRule { itemId="honey", gatherByDefault=true, hint="Собери мёд с улья после изучения пчеловодства или купи у пчеловода в западной части деревни." } },
        { "crop_waste", new AcquisitionRule { itemId="crop_waste", hint="Растительные отходы остаются после сбора урожая." } },
        { "peat", new AcquisitionRule { itemId="peat", hint="Компостная куча: 8 отходов → 6 торфа. Можно купить у пастуха." } },
        { "nails_bloody", new AcquisitionRule { itemId="nails_bloody", hint="Железные девы в подземелье, начиная с 4 этажа. Сохрани 5 для Змея." } },
        { "faith", new AcquisitionRule { itemId="faith", hint="Проповедь в день Гордыни; иногда исповедальня." } },
        { "acid", new AcquisitionRule { itemId="acid", hint="Клото на болоте продаёт кислоту; альтернатива — алхимия II." } },
        { "sand_river", new AcquisitionRule { itemId="sand_river", hint="Песчаный берег реки западнее кладбища." } },
        { "fruit:apple_red_crop", new AcquisitionRule { itemId="fruit:apple_red_crop", hint="Красные яблоки с яблонь." } },
        { "hop_crop", new AcquisitionRule { itemId="hop_crop", hint="Для алхимии подходит хмель любого качества. Другие способы используют паутину или пирит." } },
        { "pail_water", new AcquisitionRule { itemId="pail_water", hint="Набери ведро в колодце у дома. Используй его в рюкзаке, чтобы получить воду." } }
    };
}
