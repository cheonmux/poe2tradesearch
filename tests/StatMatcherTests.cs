using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization.Json;
using Xunit;

namespace Poe2TradeSearch.Tests
{
    public class StatMatcherTests
    {
        private static readonly PoeData sFilters = LoadFilters();
        private static readonly StatMatcher sKorean = new StatMatcher(sFilters);

        private static string DataPath(string name)
        {
            return Path.Combine(AppContext.BaseDirectory, "Data", name);
        }

        private static PoeData LoadFilters()
        {
            using (FileStream file = File.OpenRead(DataPath("FiltersKO.json.gz")))
            using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
                return (PoeData)new DataContractJsonSerializer(typeof(PoeData)).ReadObject(gzip);
        }

        public static IEnumerable<object[]> TradeStats()
        {
            return File.ReadAllLines(DataPath("trade_stats.tsv")).Where(l => l != "" && !l.StartsWith("#"))
                .Select(l => l.Split('\t')).Select(c => new object[] { c[0], c[1] == "1", c[2], c[3], c[4], c.Length > 5 });
        }

        // 거래소 매물의 옵션 문구를 넣었을 때, 거래소가 알려 준 ID로 검색되어야 한다.
        [Theory]
        [MemberData(nameof(TradeStats))]
        public void 거래소_정답과_같은_옵션을_찾는다(string category, bool isQuiver, string kind, string line, string statId, bool knownIssue)
        {
            string[] found = SearchedIds(sKorean.Find(line.Replace("\\n", "\n"), category, isQuiver));
            bool correct = found.Contains(statId.Split('.').Last());
            if (knownIssue)
                Assert.False(correct, "알려진 문제가 해결됐습니다. trade_stats.tsv에서 표시를 지우세요: " + line);
            else
                Assert.True(correct, "[" + category + "/" + kind + "] " + line + " → " + (found.Length == 0 ? "찾지 못함" : string.Join(", ", found)) + " (정답 " + statId + ")");
        }

        // 앱은 문구가 같은 stat을 묶어서 "하나 이상 일치"로 검색한다(CreateJson). 묶인 ID까지 모두 돌려준다.
        private static string[] SearchedIds(StatMatch match)
        {
            if (match == null) return new string[0];
            return match.Candidates.SelectMany(candidate =>
            {
                DataResult group = sFilters.Result.First(r => r.Entries.Any(e => e.Id == candidate.ID));
                return StatMatcher.FindSameTextStats(group.Entries.First(e => e.Id == candidate.ID), group.Entries);
            }).Select(e => e.Id.Split('.').Last()).Distinct().ToArray();
        }
    }
}
