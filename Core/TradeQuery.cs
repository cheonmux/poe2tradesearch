using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Poe2TradeSearch
{
    // 비로그인 거래소는 빈 속성 필터도 복잡도에 반영한다. 유효한 조건만 모델에 넣는다.
    internal static class TradeQuery
    {
        private const double Unset = 99999;

        private static q_Min_And_Max Range(double min, double max)
        {
            if (min == Unset && max == Unset) return null;
            return new q_Min_And_Max
            {
                Min = min == Unset ? (double?)null : min,
                Max = max == Unset ? (double?)null : max
            };
        }

        private static q_Option Option(string value)
        {
            return string.IsNullOrEmpty(value) || value == "any" ? null : new q_Option { Option = value };
        }

        // 서버 언어의 목록에서 베이스가 단 하나의 대분류를 확정할 때만 중복 조건을 뺀다.
        private static bool BaseImpliesCategory(PoeData items, string type, string category)
        {
            if (string.IsNullOrEmpty(type) || items?.Result == null ||
                (category != "weapon" && category != "armour" && category != "accessory")) return false;

            bool found = false;
            foreach (DataResult group in items.Result)
            {
                if (group.Entries == null || !Array.Exists(group.Entries, e => e.Type == type)) continue;
                if (group.Id != category) return false;
                found = true;
            }
            return found;
        }

        internal static string Build(ItemBaseName item, ItemOption options, string rarity, string typeOption,
            int server, int days, PoeData items, PoeData stats)
        {
            var data = new JsonData();
            q_Query query = data.Query;
            string kind = item.Ids.Length == 0 ? "" : item.Ids[0];
            string category = kind == "jewel" ? kind : string.Join(".", item.Ids);
            if (options.ByType && !string.IsNullOrEmpty(typeOption)) category = typeOption;
            if (!options.ByType)
            {
                string name = server == 1 ? item.NameEN : item.NameKR;
                string type = server == 1 ? item.TypeEN : item.TypeKR;
                if (rarity == "unique" && !string.IsNullOrEmpty(name)) query.Name = name;
                if (kind == "prophecy") query.Name = type;
                else if (category == "monster.sample") query.Term = type;
                else if ((kind != "jewel" || query.Name != null) && !string.IsNullOrEmpty(type))
                    query.Type = type;
                if (BaseImpliesCategory(items, query.Type, category)) category = null;
            }

            var filters = new q_Filters();
            var types = new q_Type_filters_filters
            {
                Category = Option(category),
                Rarity = Option(rarity),
                Quality = options.ChkQuality ? Range(options.QualityMin, options.QualityMax) : null
            };
            if (types.Category != null || types.Rarity != null || types.Quality != null)
                filters.Type = new q_Type_filters { Filters = types };

            var price = options.PriceMin > 0 ? Range(options.PriceMin, Unset) : null;
            if (days > 0 || price != null)
            {
                filters.Trade = new q_Trade_filters();
                if (days > 0)
                    filters.Trade.Filters.Indexed = Option(days < 3 ? "1day" : days < 7 ? "3days" : days < 14 ? "1week" : "2weeks");
                filters.Trade.Filters.Price = price;
            }

            var level = options.ChkLv ? Range(options.LvMin, options.LvMax) : null;
            var misc = new q_Misc_filters_filters
            {
                Corrupted = Option(options.Corrupt == 1 ? "true" : options.Corrupt == 2 ? "false" : null),
                Identified = options.ChkUnidentify ? Option("false") : null,
                Gem_level = kind == "gem" ? level : null,
                Ilvl = kind != "gem" && kind != "map" ? level : null
            };
            if (misc.Corrupted != null || misc.Identified != null || misc.Gem_level != null || misc.Ilvl != null)
                filters.Misc = new q_Misc_filters { Filters = misc };

            if (kind == "map" && level != null)
            {
                filters.Map = new q_Map_filters();
                filters.Map.Filters.Tier = level;
            }
            var sockets = options.ChkSocket ? Range(options.SocketMin, options.SocketMax) : null;
            if (sockets != null)
            {
                filters.Equipment = new q_Equipment_filters();
                filters.Equipment.Filters.RuneSockets = sockets;
            }

            var and = new List<q_Stats_filters>();
            var groups = new List<q_Stats>();
            foreach (Itemfilter row in options.itemfilters)
            {
                if (row.disabled) continue;
                var range = Range(row.min, row.max);
                string id = row.id;
                if (id.StartsWith("map.") || id.StartsWith("equip."))
                {
                    if (range == null) continue;
                    if (id.StartsWith("map."))
                    {
                        if (filters.Map == null) filters.Map = new q_Map_filters();
                        filters.Map.Filters.Set(id.Substring(4), range);
                    }
                    else
                    {
                        if (filters.Equipment == null) filters.Equipment = new q_Equipment_filters();
                        filters.Equipment.Filters.Set(id.Substring(6), range);
                    }
                    continue;
                }

                if (string.IsNullOrWhiteSpace(row.text)) continue;
                string prefix = id.Split('.')[0];
                if (kind == "weapon" && Regex.IsMatch(id, @"^pseudo.pseudo_adds_[a-z]+_damage$"))
                    id += "_to_attacks";

                DataResult group = RS.lFilterType.TryGetValue(prefix, out string label)
                    ? Array.Find(stats.Result, g => g.Label == label) : null;
                DataEntrie entry = group?.Entries == null ? null : Array.Find(group.Entries, e => e.Id == id);
                if (entry == null)
                {
                    row.isNull = true;
                    continue;
                }

                // 수치 없는 고유 옵션도 존재 자체가 조건이다. 같은 문구의 여러 ID는 한 그룹으로 유지한다.
                q_Stats_filters Stat(string statId) => new q_Stats_filters { Id = statId, Value = range ?? new q_Min_And_Max() };
                DataEntrie[] twins = StatMatcher.FindSameTextStats(entry, group.Entries);
                if (twins.Length > 1)
                    groups.Add(new q_Stats
                    {
                        Type = "count", Value = new q_Min_And_Max { Min = 1 },
                        Filters = Array.ConvertAll(twins, t => Stat(t.Id))
                    });
                else
                    and.Add(Stat(id));
            }

            if (and.Count > 0) groups.Insert(0, new q_Stats { Type = "and", Filters = and.ToArray() });
            if (groups.Count > 0) query.Stats = groups.ToArray();
            if (filters.Type != null || filters.Misc != null || filters.Trade != null ||
                filters.Map != null || filters.Equipment != null) query.Filters = filters;
            return Json.Serialize<JsonData>(data);
        }
    }
}
