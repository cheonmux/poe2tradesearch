using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

namespace Poe2TradeSearch.Tests
{
    public class WeaponDpsTests
    {
        [Theory]
        [InlineData("414-1,043 (augmented)", 1457)]
        [InlineData("27-36 (fire), 9-13 (cold), 5-82 (lightning)", 172)]
        [InlineData("1,021-2,345 (화염), 1,000-1,100 (냉기)", 5466)]
        [InlineData("", 0)]
        [InlineData(null, 0)]
        public void 피해_문자열을_더한다(string text, double expected)
        {
            Assert.Equal(expected, WeaponDps.SumDamage(text));
        }

        // 고객 제보: 최대 피해가 1,000 이상이면 DPS가 크게 낮게 나왔다 (990 → 136).
        [Fact]
        public void 천_단위_쉼표가_있어도_DPS가_맞는다()
        {
            WeaponDps dps = WeaponDps.Calculate("76-127 (augmented)", "4-1,305 (lightning)", "", "1.31 (augmented)", "20", true);
            Assert.Equal(990.36, dps.Total, 2);
        }

        [Theory]
        [InlineData("", false, 575.4, true)]
        [InlineData("20", false, 479.5, false)]
        [InlineData("", true, 479.5, false)]
        public void 타락하지_않은_퀄리티_20_미만만_환산한다(string quality, bool corrupted, double physical, bool converted)
        {
            WeaponDps dps = WeaponDps.Calculate("277-408", "", "", "1.40", quality, corrupted);
            Assert.Equal(physical, dps.Physical, 2);
            Assert.Equal(converted, dps.IsConvertedToQuality20);
        }

        public static IEnumerable<object[]> TradeWeapons()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", "trade_weapons.tsv");
            return File.ReadAllLines(path).Where(l => l != "" && !l.StartsWith("#")).Select((l, i) => new object[] { i + 1, l });
        }

        // "정확히" 검색 범위에 거래소가 가진 실제 값이 들어 있어야 자기 자신이 검색된다.
        [Theory]
        [MemberData(nameof(TradeWeapons))]
        public void 거래소_값이_검색_범위에_들어간다(int row, string line)
        {
            string[] c = line.Split('\t');
            WeaponDps dps = WeaponDps.Calculate(c[1], c[2], c[3], c[4], c[5], c[6] == "1");
            string[] ids = { WeaponDps.PhysicalId, WeaponDps.ElementalId, WeaponDps.TotalId };
            for (int i = 0; i < ids.Length; i++)
            {
                double trade = double.Parse(c[7 + i], CultureInfo.InvariantCulture);
                double min = dps.GetSearchMin(ids[i]);
                double max = dps.GetExactMax(ids[i], min);
                Assert.True(trade >= min - 0.001 && trade <= max + 0.001,
                    row + "번 " + c[0] + " " + ids[i] + ": 거래소 " + trade + ", 범위 " + min + "~" + max);
            }
        }
    }
}
