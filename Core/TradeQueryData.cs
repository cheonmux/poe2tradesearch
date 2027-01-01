using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Poe2TradeSearch
{
    [DataContract]
    public class Itemfilter
    {
        public string id;
        public string text;
        public double max;
        public double min;
        public bool disabled;
        public bool isNull = false;
    }

    [DataContract]
    public class ItemOption
    {
        public byte RarityAt;
        public byte Corrupt;
        public bool ByType;
        public bool ChkLv;
        public bool ChkSocket;
        public bool ChkQuality;
        public bool ChkUnidentify;
        public double SocketMin;
        public double SocketMax;
        public double LinkMin;
        public double LinkMax;
        public double QualityMin;
        public double QualityMax;
        public double LvMin;
        public double LvMax;
        public double PriceMin;
        public List<Itemfilter> itemfilters = new List<Itemfilter>();
    }

    [DataContract]
    public class ItemBaseName
    {
        public string[] Ids;
        public string NameKR;
        public string TypeKR;
        public string NameEN;
        public string TypeEN;
        public byte LangType;
    }

    [DataContract]
    internal class q_Option
    {
        [DataMember(Name = "option")]
        internal string Option;
    }

    [DataContract]
    internal class q_Min_And_Max
    {
        [DataMember(Name = "min", EmitDefaultValue = false)]
        internal double? Min;

        [DataMember(Name = "max", EmitDefaultValue = false)]
        internal double? Max;
    }

    [DataContract]
    internal class q_Type_filters_filters
    {
        [DataMember(Name = "category", EmitDefaultValue = false)]
        internal q_Option Category = null;

        [DataMember(Name = "rarity", EmitDefaultValue = false)]
        internal q_Option Rarity;

        [DataMember(Name = "quality", EmitDefaultValue = false)]
        internal q_Min_And_Max Quality;
    }

    [DataContract]
    internal class q_Type_filters
    {
        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Type_filters_filters Filters = new q_Type_filters_filters();
    }

    [DataContract]
    internal class q_Equipment_filters_filters
    {
        [DataMember(Name = "rune_sockets", EmitDefaultValue = false)]
        internal q_Min_And_Max RuneSockets = null;
        [DataMember(Name = "pdps", EmitDefaultValue = false)]
        internal q_Min_And_Max Pdps = null;
        [DataMember(Name = "edps", EmitDefaultValue = false)]
        internal q_Min_And_Max Edps = null;
        [DataMember(Name = "dps", EmitDefaultValue = false)]
        internal q_Min_And_Max Dps = null;

        // id = pdps / edps / dps
        internal void Set(string id, q_Min_And_Max value)
        {
            switch (id)
            {
                case "pdps": Pdps = value; break;
                case "edps": Edps = value; break;
                case "dps": Dps = value; break;
            }
        }
    }

    [DataContract]
    internal class q_Equipment_filters
    {
        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Equipment_filters_filters Filters = new q_Equipment_filters_filters();
    }

    [DataContract]
    internal class q_Misc_filters_filters
    {
        [DataMember(Name = "ilvl", EmitDefaultValue = false)]
        internal q_Min_And_Max Ilvl;

        [DataMember(Name = "gem_level", EmitDefaultValue = false)]
        internal q_Min_And_Max Gem_level;

        [DataMember(Name = "corrupted", EmitDefaultValue = false)]
        internal q_Option Corrupted;

        [DataMember(Name = "identified", EmitDefaultValue = false)]
        internal q_Option Identified;
    }

    [DataContract]
    internal class q_Misc_filters
    {
        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Misc_filters_filters Filters = new q_Misc_filters_filters();
    }

    [DataContract]
    internal class q_Map_filters_filters
    {
        [DataMember(Name = "map_tier", EmitDefaultValue = false)]
        internal q_Min_And_Max Tier = null;
        [DataMember(Name = "map_revives", EmitDefaultValue = false)]
        internal q_Min_And_Max Revives = null;
        [DataMember(Name = "map_iir", EmitDefaultValue = false)]
        internal q_Min_And_Max Iir = null;
        [DataMember(Name = "map_packsize", EmitDefaultValue = false)]
        internal q_Min_And_Max Packsize = null;
        [DataMember(Name = "map_bonus", EmitDefaultValue = false)]
        internal q_Min_And_Max Bonus = null;
        [DataMember(Name = "map_magic_monsters", EmitDefaultValue = false)]
        internal q_Min_And_Max MagicMonsters = null;
        [DataMember(Name = "map_rare_monsters", EmitDefaultValue = false)]
        internal q_Min_And_Max RareMonsters = null;

        // id = RS.lWaystoneProperty 값 (map_iir 등)
        internal void Set(string id, q_Min_And_Max value)
        {
            switch (id)
            {
                case "map_revives": Revives = value; break;
                case "map_iir": Iir = value; break;
                case "map_packsize": Packsize = value; break;
                case "map_bonus": Bonus = value; break;
                case "map_magic_monsters": MagicMonsters = value; break;
                case "map_rare_monsters": RareMonsters = value; break;
            }
        }
    }

    [DataContract]
    internal class q_Map_filters
    {
        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Map_filters_filters Filters = new q_Map_filters_filters();
    }

    [DataContract]
    internal class q_Trade_filters_filters
    {
        [DataMember(Name = "indexed", EmitDefaultValue = false)]
        internal q_Option Indexed;

        [DataMember(Name = "price", EmitDefaultValue = false)]
        internal q_Min_And_Max Price;
    }

    [DataContract]
    internal class q_Trade_filters
    {
        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Trade_filters_filters Filters = new q_Trade_filters_filters();
    }

    [DataContract]
    internal class q_Filters
    {
        [DataMember(Name = "type_filters", EmitDefaultValue = false)]
        internal q_Type_filters Type;

        [DataMember(Name = "equipment_filters", EmitDefaultValue = false)]
        internal q_Equipment_filters Equipment = null;

        [DataMember(Name = "map_filters", EmitDefaultValue = false)]
        internal q_Map_filters Map = null;

        [DataMember(Name = "misc_filters", EmitDefaultValue = false)]
        internal q_Misc_filters Misc = null;

        [DataMember(Name = "trade_filters", EmitDefaultValue = false)]
        internal q_Trade_filters Trade;
    }

    [DataContract]
    internal class q_Stats_filters
    {
        [DataMember(Name = "id")]
        internal string Id;

        [DataMember(Name = "value")]
        internal q_Min_And_Max Value;
    }

    [DataContract]
    internal class q_Stats
    {
        [DataMember(Name = "type", EmitDefaultValue = false)]
        internal string Type;

        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Stats_filters[] Filters;

        // type이 "count"일 때만 사용 (Filters 중 Min개 이상 일치). "and" 그룹은 null로 두어 직렬화에서 뺀다.
        [DataMember(Name = "value", EmitDefaultValue = false)]
        internal q_Min_And_Max Value;
    }

    [DataContract]
    internal class q_Sort
    {
        [DataMember(Name = "price", EmitDefaultValue = false)]
        internal string Price = "asc";
    }

    [DataContract]
    internal class q_Query
    {
        [DataMember(Name = "status", Order = 0)]
        internal q_Option Status = new q_Option { Option = "securable" };

        [DataMember(Name = "name", EmitDefaultValue = false)]
        internal string Name;

        [DataMember(Name = "term", EmitDefaultValue = false)]
        internal string Term;

        [DataMember(Name = "type", EmitDefaultValue = false)]
        internal string Type;

        [DataMember(Name = "stats", EmitDefaultValue = false)]
        internal q_Stats[] Stats;

        [DataMember(Name = "filters", EmitDefaultValue = false)]
        internal q_Filters Filters;
    }

    [DataContract]
    internal class JsonData
    {
        [DataMember(Name = "query")]
        internal q_Query Query = new q_Query();

        [DataMember(Name = "sort")]
        internal q_Sort Sort = new q_Sort();
    }
}
