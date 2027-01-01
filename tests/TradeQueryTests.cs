using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text.Json;
using Xunit;

namespace Poe2TradeSearch.Tests
{
    public class TradeQueryTests
    {
        private static readonly PoeData Stats = LoadStats();

        private static PoeData LoadStats()
        {
            using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "FiltersKO.json.gz")))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
                return (PoeData)new DataContractJsonSerializer(typeof(PoeData)).ReadObject(gzip);
        }

        private static Itemfilter Row(string id, double min = 99999, bool disabled = false)
        {
            return new Itemfilter { id = id, text = id, min = min, max = 99999, disabled = disabled };
        }

        private static JsonElement Build(string kind, string type, ItemOption options, string rarity = null,
            string name = null, int days = 0, string typeOption = "", int server = 0, string[] categories = null)
        {
            var item = new ItemBaseName { Ids = kind.Split('.'), NameKR = name, TypeKR = type, TypeEN = "English base", NameEN = "English name" };
            var items = new PoeData
            {
                Result = (categories ?? new[] { kind }).Select(c => new DataResult
                {
                    Id = c, Entries = new[] { new DataEntrie { Type = server == 0 ? type : item.TypeEN } }
                }).ToArray()
            };
            string json = TradeQuery.Build(item, options, rarity, typeOption, server, days, items, Stats);
            Assert.DoesNotContain("99999", json);
            Assert.DoesNotContain("\"any\"", json);
            Assert.DoesNotContain("\"disabled\"", json);
            Assert.DoesNotContain(":null", json);
            using (var doc = JsonDocument.Parse(json))
            {
                Assert.Equal("asc", doc.RootElement.GetProperty("sort").GetProperty("price").GetString());
                var query = doc.RootElement.GetProperty("query");
                Assert.Equal("securable", query.GetProperty("status").GetProperty("option").GetString());
                return query.Clone();
            }
        }

        private static JsonElement Group(JsonElement query, string group)
        {
            return query.GetProperty("filters").GetProperty(group + "_filters").GetProperty("filters");
        }

        // 2027-01-01 카카오 거래소 HTTP 400 로그의 두 장비. 사용자가 선택한 조건은 유지한다.
        [Fact]
        public void 제르피의_모포_빈_필터를_빼고_수치_없는_옵션과_음수는_유지한다()
        {
            var options = new ItemOption
            {
                Corrupt = 2,
                itemfilters =
                {
                    Row("implicit.stat_3863309166", 1, true), Row("explicit.stat_1999113824", 230),
                    Row("explicit.stat_1921812304", 1), Row("explicit.stat_2658030522"),
                    Row("explicit.stat_3626423489", -43), Row("explicit.stat_774600046", 4), Row("explicit.stat_1404607671")
                }
            };
            var q = Build("armour", "청산인 재킷", options, "unique", "제르피의 모포", 7);
            Assert.Equal("제르피의 모포", q.GetProperty("name").GetString());
            Assert.Equal("청산인 재킷", q.GetProperty("type").GetString());
            Assert.Equal("{\"rarity\":{\"option\":\"unique\"}}", Group(q, "type").GetRawText());
            Assert.Equal("{\"corrupted\":{\"option\":\"false\"}}", Group(q, "misc").GetRawText());
            Assert.Equal("{\"indexed\":{\"option\":\"1week\"}}", Group(q, "trade").GetRawText());
            var rows = q.GetProperty("stats")[0].GetProperty("filters");
            Assert.Equal(options.itemfilters.Skip(1).Select(f => f.id), rows.EnumerateArray().Select(r => r.GetProperty("id").GetString()));
            Assert.Equal("{}", rows[2].GetProperty("value").GetRawText());
            Assert.Equal("{\"min\":-43}", rows[3].GetProperty("value").GetRawText());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void 달의_목걸이_정신력_두_ID와_저항을_보존한다(bool full)
        {
            var options = new ItemOption
            {
                Corrupt = 2,
                itemfilters =
                {
                    Row("implicit.stat_3489782002", 26, true), Row("explicit.stat_803737631", 121, !full),
                    Row("explicit.stat_1444556985", 14, !full), Row("explicit.stat_3981240776", 34),
                    Row(full ? "pseudo.pseudo_total_cold_resistance" : "pseudo.pseudo_total_resistance", 18),
                    Row("pseudo.pseudo_total_strength", 28), Row("pseudo.pseudo_number_of_empty_prefix_mods", 1, true)
                }
            };
            var q = Build("accessory", "달의 목걸이", options, "rare", "희귀 이름", 7);
            Assert.False(q.TryGetProperty("name", out _));
            Assert.Equal("{\"rarity\":{\"option\":\"rare\"}}", Group(q, "type").GetRawText());
            var stats = q.GetProperty("stats");
            Assert.Equal(full ? 4 : 2, stats[0].GetProperty("filters").GetArrayLength());
            Assert.Equal("count", stats[1].GetProperty("type").GetString());
            Assert.Equal(1, stats[1].GetProperty("value").GetProperty("min").GetInt32());
            var spirit = stats[1].GetProperty("filters");
            Assert.Equal(new[] { "explicit.stat_2704225257", "explicit.stat_3981240776" },
                spirit.EnumerateArray().Select(r => r.GetProperty("id").GetString()).OrderBy(id => id));
            Assert.All(spirit.EnumerateArray(), r => Assert.Equal(34, r.GetProperty("value").GetProperty("min").GetInt32()));
        }

        [Fact]
        public void 유형_검색과_중복_베이스는_카테고리를_유지한다()
        {
            var q = Build("weapon", "검", new ItemOption { ByType = true }, typeOption: "weapon.twosword");
            Assert.False(q.TryGetProperty("type", out _));
            Assert.Equal("weapon.twosword", Group(q, "type").GetProperty("category").GetProperty("option").GetString());
            foreach (var categories in new[] { new[] { "weapon", "armour" }, new string[0] })
            {
                q = Build("weapon", "검", new ItemOption(), categories: categories);
                Assert.Equal("weapon", Group(q, "type").GetProperty("category").GetProperty("option").GetString());
            }
        }

        [Fact]
        public void 글로벌_베이스_검색에_빈_그룹을_보내지_않는다()
        {
            var o = new ItemOption { ChkQuality = true, QualityMin = 99999, QualityMax = 99999,
                itemfilters = { Row("equip.dps", 10, true), Row("explicit.stat_803737631", 5, true) } };
            var q = Build("weapon", "검", o, "any", server: 1);
            Assert.Equal("English base", q.GetProperty("type").GetString());
            Assert.False(q.TryGetProperty("stats", out _));
            Assert.False(q.TryGetProperty("filters", out _));
        }

        [Fact]
        public void 레벨_홈_퀄리티_가격과_DPS의_실제_범위만_보낸다()
        {
            var o = new ItemOption { ChkQuality = true, QualityMin = 0, QualityMax = 99999,
                ChkSocket = true, SocketMin = 2, SocketMax = 99999, ChkLv = true, LvMin = 99999, LvMax = 80,
                ChkUnidentify = true, PriceMin = 0.5, itemfilters = { Row("equip.dps", 450) } };
            var q = Build("weapon", "검", o);
            Assert.Equal("{\"min\":0}", Group(q, "type").GetProperty("quality").GetRawText());
            Assert.Equal("{\"max\":80}", Group(q, "misc").GetProperty("ilvl").GetRawText());
            Assert.Equal("false", Group(q, "misc").GetProperty("identified").GetProperty("option").GetString());
            Assert.Equal("{\"min\":2}", Group(q, "equipment").GetProperty("rune_sockets").GetRawText());
            Assert.Equal("{\"min\":450}", Group(q, "equipment").GetProperty("dps").GetRawText());
            Assert.Equal("{\"price\":{\"min\":0.5}}", Group(q, "trade").GetRawText());
        }

        [Fact]
        public void 젬과_경로석의_레벨_및_속성은_각각의_전용_필터로_간다()
        {
            var o = new ItemOption { ChkLv = true, LvMin = 15, LvMax = 99999 };
            var q = Build("gem", "젬", o);
            Assert.Equal("{\"gem_level\":{\"min\":15}}", Group(q, "misc").GetRawText());
            o.itemfilters.Add(Row("map.map_iir", 45));
            q = Build("map", "경로석", o);
            Assert.False(q.GetProperty("filters").TryGetProperty("misc_filters", out _));
            Assert.Equal("{\"min\":15}", Group(q, "map").GetProperty("map_tier").GetRawText());
            Assert.Equal("{\"min\":45}", Group(q, "map").GetProperty("map_iir").GetRawText());
        }

        [Theory]
        [InlineData("쿼리가 너무 복잡합니다. 사용하는 필터 개수를 줄이십시오.", true)]
        [InlineData("Query is too complex. Please reduce the amount of filters used.", true)]
        [InlineData("Invalid query", false)]
        public void 거래소_복잡도_오류만_구분한다(string message, bool expected)
        {
            string body = "{\"error\":{\"code\":2,\"message\":\"" + message + "\"}}";
            Assert.Equal(expected, TradeSearchError.Parse(body).TooComplex);
            Assert.False(TradeSearchError.Parse("<html>Bad Request</html>").TooComplex);
        }
    }
}
