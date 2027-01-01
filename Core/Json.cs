using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Poe2TradeSearch
{
    internal static class Json
    {
        internal static string Serialize<T>(object obj) where T : class
        {
            DataContractJsonSerializer dcsJson = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream mS = new MemoryStream())
            {
                dcsJson.WriteObject(mS, obj);
                return Encoding.UTF8.GetString(mS.ToArray());
            }
        }

        internal static T Deserialize<T>(string strData) where T : class
        {
            DataContractJsonSerializer dcsJson = new DataContractJsonSerializer(typeof(T));
            byte[] byteArray = Encoding.UTF8.GetBytes(strData);
            using (MemoryStream mS = new MemoryStream(byteArray))
            {
                return (dcsJson.ReadObject(mS) as T);
            }
        }
    }
}
