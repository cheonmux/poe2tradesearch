using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2TradeSearch
{
    /// <summary>
    /// 무기 DPS 계산과 검색 범위. 화면 코드를 쓰지 않으므로 tests/에서 그대로 검사한다.
    /// 거래소 pdps/edps/dps와 같은 기준: 타락하지 않은 퀄리티 20% 미만 무기의 물리 피해는 퀄 20으로 환산한다.
    /// </summary>
    internal sealed class WeaponDps
    {
        internal const string PhysicalId = "pdps";
        internal const string ElementalId = "edps";
        internal const string TotalId = "dps";

        internal double Physical { get; private set; }
        internal double Elemental { get; private set; }
        internal double Total { get; private set; } // 물리 + 원소 + 카오스
        internal bool IsConvertedToQuality20 { get; private set; }

        // 환산했을 때 물리·총 DPS의 최대 오차. 환산하지 않으면 0.
        private double mSlack = 0;

        private WeaponDps() { }

        /// <summary>인자는 클립보드 표시값 그대로. 예: "414-1,043 (augmented)", "1.31 (augmented)", 퀄리티 "20"</summary>
        internal static WeaponDps Calculate(string physical, string elemental, string chaos, string attacksPerSecond, string quality, bool corrupted)
        {
            double speed = ToNumber(attacksPerSecond);
            double qualityValue = ToNumber(quality);
            double physicalDamage = SumDamage(physical);
            bool convert = !corrupted && qualityValue < 20 && physicalDamage > 0;
            if (convert) physicalDamage *= 120 / (100 + qualityValue);

            WeaponDps dps = new WeaponDps();
            dps.IsConvertedToQuality20 = convert;
            // 거래소는 반올림 전 값으로 환산한다. 표시값으로 환산하면 최소·최대 피해가 각각 1.1까지 어긋난다.
            dps.mSlack = convert ? 1.1 * speed : 0;
            dps.Physical = physicalDamage / 2 * speed;
            dps.Elemental = SumDamage(elemental) / 2 * speed;
            dps.Total = dps.Physical + dps.Elemental + SumDamage(chaos) / 2 * speed;
            return dps;
        }

        internal double Get(string id)
        {
            switch (id)
            {
                case PhysicalId: return Physical;
                case ElementalId: return Elemental;
                case TotalId: return Total;
                default: throw new ArgumentException("알 수 없는 DPS 종류: " + id);
            }
        }

        /// <summary>검색 최솟값. 자기 자신이 빠지지 않게 오차를 빼고 내림한다.</summary>
        internal double GetSearchMin(string id)
        {
            return Math.Max(0, Math.Floor(Get(id) - SlackOf(id)));
        }

        /// <summary>"정확히" 검색의 최댓값. 최솟값이 내림한 값이라 1을 더하고, 환산했으면 오차만큼 더 넓힌다.</summary>
        internal double GetExactMax(string id, double min)
        {
            return min + 1 + Math.Ceiling(SlackOf(id) * 2);
        }

        /// <summary>
        /// "4-1,305 (lightning), 10-20 (cold)" → 최소+최대의 합.
        /// 1,000 이상은 천 단위 쉼표가 붙으므로 먼저 뗀다. 원소 구분 쉼표는 뒤에 공백이 있어 남는다.
        /// </summary>
        internal static double SumDamage(string damage)
        {
            string text = Regex.Replace(damage ?? "", @"\([^)]*\)", "");
            text = Regex.Replace(text, @"(?<=[0-9]),(?=[0-9]{3})", "");
            double sum = 0;
            foreach (Match m in Regex.Matches(text, @"([0-9]+)\s*-\s*([0-9]+)"))
                sum += ToNumber(m.Groups[1].Value) + ToNumber(m.Groups[2].Value);
            return sum;
        }

        // 퀄 20 환산은 물리 피해에만 있으므로 원소 DPS에는 오차가 없다.
        private double SlackOf(string id)
        {
            return id == ElementalId ? 0 : mSlack;
        }

        private static double ToNumber(string text)
        {
            double value;
            string digits = Regex.Replace(text ?? "", "[^0-9.]", "");
            return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : 0;
        }
    }
}
