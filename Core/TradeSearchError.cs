using System;
using System.Runtime.Serialization;

namespace Poe2TradeSearch
{
    [DataContract]
    internal class TradeSearchError
    {
        [DataMember(Name = "error")]
        internal Detail Error = null;

        [DataContract]
        internal class Detail
        {
            [DataMember(Name = "code")]
            internal int Code = 0;

            [DataMember(Name = "message")]
            internal string Message = null;
        }

        // code 2는 다른 잘못된 검색 조건에도 사용되므로 오류 문구까지 확인한다.
        internal bool TooComplex
        {
            get
            {
                string message = Error?.Message ?? "";
                return Error?.Code == 2 && (message.Contains("너무 복잡") ||
                    message.IndexOf("too complex", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        internal static TradeSearchError Parse(string body)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(body))
                    return Json.Deserialize<TradeSearchError>(body) ?? new TradeSearchError();
            }
            catch (SerializationException ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            return new TradeSearchError();
        }
    }
}
