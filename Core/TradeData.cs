using System.Runtime.Serialization;

namespace Poe2TradeSearch
{
    // 거래소 data/stats, items, static 응답 모델
    [DataContract]
    internal class PoeData
    {
        [DataMember(Name = "result")]
        internal DataResult[] Result = null;

        [DataMember(Name = "upddate")]
        internal string Upddate = null;
    }

    [DataContract]
    internal class DataResult
    {
        [DataMember(Name = "id")]
        internal string Id = "";

        [DataMember(Name = "label")]
        internal string Label = "";

        [DataMember(Name = "entries")]
        internal DataEntrie[] Entries = null;
    }

    [DataContract]
    internal class DataEntrie
    {
        [DataMember(Name = "id")]
        internal string Id = "";

        [DataMember(Name = "name")]
        internal string Name = "";

        [DataMember(Name = "text")]
        internal string Text = "";

        [DataMember(Name = "type")]
        internal string Type = "";

        [DataMember(Name = "part")]
        internal string Part = "";

        [DataMember(Name = "flags")]
        internal DataFlags[] Flags = null;
    }

    [DataContract]
    internal class DataFlags
    {
        [DataMember(Name = "unique")]
        internal bool Unique = false;
    }

    // 옵션 종류 콤보박스의 한 항목 (ID = 거래소 stat ID)
    public class FilterEntrie
    {
        public string ID { get; set; }
        public string Name { get; set; }

        public FilterEntrie(string id, string name)
        {
            this.ID = id;
            this.Name = name;
        }
    }
}
