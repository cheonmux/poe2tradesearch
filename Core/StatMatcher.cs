using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2TradeSearch
{
    /// <summary>옵션 한 줄을 거래소 stat과 맞춘 결과. 값이 없으면 Min/Max는 99999.</summary>
    internal sealed class StatMatch
    {
        internal const double None = 99999;

        internal DataEntrie Entry;                                          // 화면에 표시할 대표 stat
        internal List<FilterEntrie> Candidates = new List<FilterEntrie>();  // 비고정/분열된/제작된 등 종류별 후보
        internal double Min = None;
        internal double Max = None;
        internal bool IsResistance;
        internal bool HasLocal;                                             // 로컬(특정) stat이면 유사로 바꾸지 않는다
    }

    /// <summary>
    /// 아이템 옵션 한 줄 → 거래소 stat. 화면 코드를 쓰지 않으므로 tests/에서 거래소 매물로 검사한다.
    /// 언어별로 하나씩 만든다.
    /// </summary>
    internal sealed class StatMatcher
    {
        private sealed class IndexEntry
        {
            internal DataResult Result;
            internal DataEntrie Entrie;
        }

        // 필터 전체를 훑지 않도록 "숫자→# 정규화 + 끝 (접미) 제거" 키로 미리 색인한다. (docs/ctrlc-freeze-parsing-perf.md B안)
        private readonly Dictionary<string, List<IndexEntry>> mIndex = new Dictionary<string, List<IndexEntry>>();

        internal StatMatcher(PoeData filters)
        {
            if (filters?.Result == null) return;
            foreach (DataResult result in filters.Result)
            {
                if (result.Entries == null) continue;
                foreach (DataEntrie entrie in result.Entries)
                {
                    string key = FilterIndexKey(entrie.Text);
                    if (!mIndex.TryGetValue(key, out List<IndexEntry> list))
                        mIndex[key] = list = new List<IndexEntry>();
                    list.Add(new IndexEntry { Result = result, Entrie = entrie });
                }
            }
        }

        /// <summary>이 문구의 stat이 거래소 데이터에 있는지. 여러 줄짜리 옵션을 합칠 때 쓴다.</summary>
        internal bool Contains(string line)
        {
            return mIndex.ContainsKey(FilterIndexKey(line));
        }

        /// <summary>옵션 한 줄에 맞는 stat을 찾는다. 없으면 null. category는 "weapon", "armour" 같은 첫 분류.</summary>
        internal StatMatch Find(string optLine, string category, bool isQuiver)
        {
            // 거래소 문구에는 마릿수가 없다("처음으로 발굴되는 룬 몬스터가 희귀 몬스터") → 숫자를 떼고 맞춘다.
            string line = Regex.Replace(optLine,
                @"(처음으로 발굴되는 룬 몬스터)\s*[0-9]+(?:\([0-9]+-[0-9]+\))?마리가", "$1가");

            // "감소"/"감폭"은 거래소에 그대로 있는 옵션(플라스크 충전 소모량 등)과
            // "증가"/"증폭"의 음수로만 있는 옵션으로 나뉜다. 그대로 먼저 찾고, 없을 때만 바꿔서 찾는다.
            StatMatch match = FindText(line, category, isQuiver, false);
            if (match == null && IsDecrease(line))
                match = FindText(line.Substring(0, line.Length - 2) + (line.EndsWith("감소") ? "증가" : "증폭"), category, isQuiver, true);
            return match;
        }

        private static bool IsDecrease(string line)
        {
            return line.EndsWith("감소") || line.EndsWith("감폭");
        }

        /// <summary>
        /// 최저값 검색: "41(39-42)" → "39", "+20%(18-24%)" → "+18%". 같은 등급(tier)의 최소 굴림값으로 바꾼다.
        /// 부호(+/-)와 % 기호를 보존하여 stat 매칭을 유지한다. 범위 괄호가 없는 줄은 그대로 돌려준다.
        /// </summary>
        internal string ToLowestRoll(string line)
        {
            // 거래소에 "감소"로 있는 옵션은 범위가 "25(25-23)% 감소"처럼 거꾸로 올 수 있다 → 작은 쪽이 최저값.
            bool canBeReversed = IsDecrease(line) && Contains(line);
            return Regex.Replace(line,
                @"([+-]?)[0-9]+(?:\.[0-9]+)?(%?)\s*\(\s*([+-]?[0-9]+(?:\.[0-9]+)?)(%?)\s*-([+-]?[0-9]+(?:\.[0-9]+)?)(?:%|\s)*\)",
                m =>
                {
                    string minVal = m.Groups[3].Value;
                    string otherVal = m.Groups[5].Value;
                    if (canBeReversed && ToNumber(otherVal) < ToNumber(minVal)) minVal = otherVal;
                    string sign = minVal.StartsWith("+") || minVal.StartsWith("-") ? "" : m.Groups[1].Value;
                    string percent = m.Groups[2].Value != "" || m.Groups[4].Value != "" ? "%" : "";
                    return sign + minVal + percent;
                });
        }

        private static double ToNumber(string text)
        {
            return double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double value) ? value : StatMatch.None;
        }

        // wasDecrease: "감소"를 "증가"로 바꿔 넣은 문구면 true. 찾은 값을 음수로 돌려준다.
        private StatMatch FindText(string optMatch, string category, bool isQuiver, bool wasDecrease)
        {
            if (!mIndex.TryGetValue(FilterIndexKey(optMatch), out List<IndexEntry> indexed)) return null;
            List<DataResult> results = new List<DataResult>();
            foreach (IndexEntry item in indexed)
                if (!results.Contains(item.Result)) results.Add(item.Result);

            string valLine = Regex.Replace(optMatch, @" \([a-zA-Z]+\)", "");
            valLine = Regex.Replace(valLine, @"\([+-]?[0-9]+\.?[0-9]*-[+-]?[0-9]+\.?[0-9]*\)", "");
            // "금(자수정-토파즈)의 유산", "영원한 젊음()" 같은 텍스트 선택지/빈 괄호 제거.
            valLine = Regex.Replace(valLine, @"\([^()0-9]*\)", "");
            MatchCollection numbers = Regex.Matches(valLine, @"[-]?[0-9]+\.[0-9]+|[-]?[0-9]+");

            string input = Regex.Escape(Regex.Replace(valLine, @"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+", "#"));
            input = Regex.Replace(input, @"\\#", "[+-]?([0-9]+\\.[0-9]+|[0-9]+|\\#)");
            // 끝에 카테고리 접미(호신부)/(플라스크)/(특정) 등을 선택적으로 허용.
            Regex rgx = new Regex("^" + input + @"(\([^()]+\))?$", RegexOptions.IgnoreCase);

            StatMatch match = new StatMatch();
            foreach (DataResult result in results)
            {
                // 데이터 텍스트의 고정 숫자("1회 추가")도 #자리로 취급해 매칭.
                DataEntrie[] entries = Array.FindAll(result.Entries, x =>
                    rgx.IsMatch(x.Text) || rgx.IsMatch(Regex.Replace(x.Text, @"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+", "#")));

                // POE2 규칙 기반 특정(로컬) vs 글로벌 stat 선별
                entries = ResolveStatEntriesForCategory(entries, result.Entries, category, isQuiver);
                if (Array.Exists(entries, e => IsLocalStatEntry(e))) match.HasLocal = true;
                if (entries.Length == 0) continue;

                Array.Sort(entries, (a, b) => (b.Part ?? "").CompareTo(a.Part ?? ""));

                // 고정 숫자만 다른 옵션("민첩 10당"과 "민첩 20당")은 후보에 함께 들어온다.
                // 고정 숫자까지 같은 후보가 있으면 그것만 남긴다. 없으면 기존처럼 첫 후보를 쓴다.
                DataEntrie[] sameNumbers = Array.FindAll(entries, e => HasSameFixedNumbers(e.Text, numbers));
                if (sameNumbers.Length > 0) entries = sameNumbers;

                foreach (DataEntrie entrie in entries)
                {
                    if (!TryLocateValues(entrie.Text, numbers.Count, out int idxMin, out int idxMax)) continue;

                    match.Candidates.Add(new FilterEntrie(entrie.Id, result.Label));
                    if (match.Entry == null)
                    {
                        match.Entry = entrie;
                        match.IsResistance = RS.lResistance.ContainsKey(StatIdOf(entrie));
                        match.Min = ValueAt(numbers, idxMin, wasDecrease);
                        match.Max = ValueAt(numbers, idxMax, wasDecrease);
                    }
                    break;
                }
            }

            if (match.Entry == null) return null;
            AdjustRange(match);
            return match;
        }

        // 문구에서 첫째·둘째 #가 몇 번째 숫자인지 찾는다(없으면 -1). 고정 숫자 자리에 해당하는 숫자가 옵션 줄에 없으면 false.
        private static bool TryLocateValues(string statText, int numberCount, out int idxMin, out int idxMax)
        {
            idxMin = idxMax = -1;
            MatchCollection tokens = Regex.Matches(statText, @"[-]?[0-9]+\.[0-9]+|[-]?[0-9]+|#");
            for (int t = 0; t < tokens.Count; t++)
            {
                if (tokens[t].Value == "#")
                {
                    if (idxMin < 0) idxMin = t;
                    else if (idxMax < 0) idxMax = t;
                }
                else if (t >= numberCount) return false;
            }
            return true;
        }

        private static double ValueAt(MatchCollection numbers, int index, bool negate)
        {
            if (index < 0 || index >= numbers.Count) return StatMatch.None;
            double value = ToNumber(numbers[index].Value);
            // "감소" mod는 거래소에 "증가"(음수)로 존재 → 추출한 값을 음수로.
            return negate && value != StatMatch.None ? -value : value;
        }

        private static void AdjustRange(StatMatch match)
        {
            if (match.Min != StatMatch.None && match.Max != StatMatch.None)
            {
                // "#~# 추가"는 거래소가 평균으로 검색한다.
                if (match.Entry.Text.IndexOf("#~#") > -1)
                {
                    match.Min = Math.Truncate((match.Min + match.Max) / 2 * 10) / 10;
                    match.Max = StatMatch.None;
                }
            }
            // 값이 하나면 최솟값에 둔다. 음수도 그대로 둔다(사용자 확인): "이 값 이상" = 음수 페널티 검색에 더 정확.
            // lDefaultPosition 등록 stat만 양수→max(이하)로 전환. 상세: docs/negative-value-min-max.md
            else if (match.Min != StatMatch.None && match.Min > 0 && RS.lDefaultPosition.ContainsKey(StatIdOf(match.Entry)))
            {
                match.Max = match.Min;
                match.Min = StatMatch.None;
            }
        }

        // "explicit.stat_123" → "stat_123". 형식이 다르면 빈 문자열.
        private static string StatIdOf(DataEntrie entrie)
        {
            string[] parts = (entrie.Id ?? "").Split('.');
            return parts.Length == 2 ? parts[1] : "";
        }

        // 숫자(정수/소수)를 부호까지 #로 치환. 거래소 문구의 "+#"도 #로 맞춘다:
        // 게임 문구 "+38%"는 "#%"가 되므로, 그대로 두면 "+#%"로 색인된 옵션을 찾지 못한다.
        private static readonly Regex sNumToHash = new Regex(@"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+|[+-]#", RegexOptions.Compiled);
        // 문자열 끝의 (접미) 1개 제거. rgx가 끝 (…)를 선택 허용하므로 색인 키에서 벗겨 후보를 넓게 잡는다.
        private static readonly Regex sTrailParen = new Regex(@"\([^()]+\)$", RegexOptions.Compiled);
        // input 정규화와 동일: (en)태그, (범위), 빈/텍스트괄호 제거. (Find와 반드시 일치시킬 것)
        private static readonly Regex sEnTag = new Regex(@" \([a-zA-Z]+\)", RegexOptions.Compiled);
        private static readonly Regex sRangeParen = new Regex(@"\([+-]?[0-9]+\.?[0-9]*-[+-]?[0-9]+\.?[0-9]*\)", RegexOptions.Compiled);
        private static readonly Regex sTextParen = new Regex(@"\([^()0-9]*\)", RegexOptions.Compiled);

        // 색인/조회 공통 키. Find의 input 정규화 파이프라인과 동일하게 맞춰야 후보 누락이 없다:
        //   (en)태그 제거 → (범위) 제거 → 텍스트/빈 괄호 제거 → 숫자→# → 끝(접미) 제거 → trim/소문자.
        // rgx가 끝 (…)를 선택 허용하므로 색인/조회 양쪽에서 끝 괄호를 벗겨 같은 키로 귀결시킨다.
        internal static string FilterIndexKey(string text)
        {
            string t = text ?? "";
            t = sEnTag.Replace(t, "");
            t = sRangeParen.Replace(t, "");
            t = sTextParen.Replace(t, "");
            t = sNumToHash.Replace(t, "#");
            t = sTrailParen.Replace(t, "");
            return t.Trim().ToLowerInvariant();
        }

        /// <summary>
        /// stat 항목이 로컬(특정) 속성인지 여부 판별 (텍스트 접미사 또는 RS.lParticular 등록 여부)
        /// </summary>
        private static bool IsLocalStatEntry(DataEntrie entry)
        {
            if (entry == null) return false;
            string text = entry.Text ?? "";
            if (text.EndsWith("(특정)") || text.EndsWith("(Local)")) return true;
            string[] parts = (entry.Id ?? "").Split('.');
            return parts.Length == 2 && RS.lParticular.ContainsKey(parts[1]);
        }

        /// <summary>
        /// 거래소 문구의 고정 숫자가 아이템 옵션 줄의 같은 자리 숫자와 모두 같은지. #자리는 비교하지 않는다.
        /// </summary>
        private static bool HasSameFixedNumbers(string statText, MatchCollection lineNumbers)
        {
            MatchCollection tokens = Regex.Matches(statText ?? "", @"[-]?[0-9]+\.[0-9]+|[-]?[0-9]+|#");
            for (int t = 0; t < tokens.Count; t++)
            {
                if (tokens[t].Value == "#") continue;
                if (t >= lineNumbers.Count || lineNumbers[t].Value != tokens[t].Value) return false;
            }
            return true;
        }

        /// <summary>
        /// 같은 그룹에서 문구가 완전히 같거나 RS.lLinkedStat으로 연결된 stat 전부(자기 자신 포함, ID 중복 없음).
        /// 로컬(특정)/글로벌은 ResolveStatEntriesForCategory가 이미 골랐으므로 서로 섞지 않는다.
        /// </summary>
        internal static DataEntrie[] FindSameTextStats(DataEntrie entry, DataEntrie[] groupEntries)
        {
            bool isLocal = IsLocalStatEntry(entry);
            string[] parts = (entry.Id ?? "").Split('.');
            string linked = null;
            if (parts.Length == 2 && RS.lLinkedStat.TryGetValue(parts[1], out string linkedStat))
                linked = parts[0] + "." + linkedStat;

            HashSet<string> seen = new HashSet<string>();
            return Array.FindAll(groupEntries, e =>
                (e.Text == entry.Text || (linked != null && e.Id == linked))
                && e.Type == entry.Type && IsLocalStatEntry(e) == isLocal && seen.Add(e.Id ?? ""));
        }

        /// <summary>
        /// 로컬 stat의 성격 분류: 1 = 무기 로컬(공격 능력), 2 = 방어구 로컬(방어 능력), 0 = 글로벌/기타
        /// </summary>
        private static byte GetLocalStatKind(DataEntrie entry)
        {
            if (entry == null || !IsLocalStatEntry(entry)) return 0;
            string[] parts = (entry.Id ?? "").Split('.');
            if (parts.Length == 2 && RS.lParticular.TryGetValue(parts[1], out byte pv))
            {
                return pv;
            }

            string text = entry.Text ?? "";
            // 방어구 로컬 키워드 (방어도, 회피, 에너지 보호막, 막기 확률 등)
            if (text.IndexOf("방어도", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("회피", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("에너지 보호막", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("막기 확률", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Armour", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Evasion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Energy Shield", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Block", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 2;
            }

            // 무기 로컬 키워드 (공속, 정확도, 물리/속성 피해, 치명타 등)
            if (text.IndexOf("공격 속도", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("정확도", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("물리 피해", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("치명타", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("마무리 타격", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Attack Speed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Accuracy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Critical Strike", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Physical Damage", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 1;
            }

            return 0;
        }

        /// <summary>
        /// POE2 게임 메커니즘에 따라 아이템 부위(무기/방어구/장신구)에 적합한 최종 stat 후보군을 선별
        /// </summary>
        private static DataEntrie[] ResolveStatEntriesForCategory(DataEntrie[] candidates, DataEntrie[] allGroupEntries, string category, bool isQuiver)
        {
            if (candidates == null || candidates.Length == 0) return new DataEntrie[0];

            bool isAccessory = category == "accessory" || isQuiver;
            bool isWeapon = category == "weapon";
            bool isArmour = category == "armour" && !isQuiver;

            // 1. 장신구(반지/목걸이/허리띠) 및 화살통: 100% 글로벌 stat만 허용
            if (isAccessory)
            {
                var globals = Array.FindAll(candidates, e => !IsLocalStatEntry(e));
                if (globals.Length > 0) return globals;

                // 특정 버전만 단독 매칭된 경우, 그룹 전체에서 동명의 글로벌 stat으로 대체
                if (allGroupEntries != null && candidates.Length > 0)
                {
                    string globalText = Regex.Replace(candidates[0].Text ?? "", @"\((특정|Local)\)$", "").Trim();
                    var foundGlobals = Array.FindAll(allGroupEntries, e => !IsLocalStatEntry(e) && (e.Text ?? "").Trim() == globalText);
                    if (foundGlobals.Length > 0) return foundGlobals;
                }
                return new DataEntrie[0];
            }

            // 주얼은 캐릭터 전체에 적용되므로 같은 문구가 둘이면 글로벌을 고른다("공격 속도 #% 증가" 등).
            if (category == "jewel")
            {
                var globals = Array.FindAll(candidates, e => !IsLocalStatEntry(e));
                return globals.Length > 0 ? globals : candidates;
            }

            // 2. 무기 (Weapon):
            // - 무기 공격 옵션(공속, 물피 등)이면 무기 로컬(특정) 우선
            // - 무기에 붙은 방어구 옵션(회피, 방어도, 에쉴 등)은 캐릭터 전체 적용이므로 무조건 글로벌 선택
            if (isWeapon)
            {
                var weaponLocals = Array.FindAll(candidates, e => IsLocalStatEntry(e) && GetLocalStatKind(e) == 1);
                if (weaponLocals.Length > 0) return weaponLocals;

                // 글로벌 1개만 매칭되었는데, 그룹 내에 무기 로컬(특정) 버전이 존재하는 경우 교체
                if (candidates.Length == 1 && !IsLocalStatEntry(candidates[0]) && allGroupEntries != null)
                {
                    string localTextKR = (candidates[0].Text ?? "") + "(특정)";
                    string localTextEN = (candidates[0].Text ?? "") + " (Local)";
                    var foundLocals = Array.FindAll(allGroupEntries, e =>
                        (e.Text == localTextKR || e.Text == localTextEN) && GetLocalStatKind(e) == 1);
                    if (foundLocals.Length > 0) return foundLocals;
                }

                // 방어구 로컬(kind == 2)을 제거하고 글로벌 stat만 남김
                var nonArmourLocals = Array.FindAll(candidates, e => !(IsLocalStatEntry(e) && GetLocalStatKind(e) == 2));
                if (nonArmourLocals.Length > 0 && Array.Exists(nonArmourLocals, e => !IsLocalStatEntry(e)))
                {
                    return Array.FindAll(nonArmourLocals, e => !IsLocalStatEntry(e));
                }

                // 방어구 로컬만 단독 매칭된 경우, 그룹 전체에서 글로벌 stat으로 대체
                if (allGroupEntries != null && candidates.Length > 0)
                {
                    string globalText = Regex.Replace(candidates[0].Text ?? "", @"\((특정|Local)\)$", "").Trim();
                    var foundGlobals = Array.FindAll(allGroupEntries, e => !IsLocalStatEntry(e) && (e.Text ?? "").Trim() == globalText);
                    if (foundGlobals.Length > 0) return foundGlobals;
                }

                return nonArmourLocals.Length > 0 ? nonArmourLocals : candidates;
            }

            // 3. 방어구 (Armour):
            // - 방어구 방어 옵션(방어도, 회피, 에쉴, 막기 등)이면 방어구 로컬(특정) 우선
            // - 방어구에 붙은 공격 옵션(공속, 물피 추가 등)은 캐릭터 전체 적용이므로 무조건 글로벌 선택
            if (isArmour)
            {
                var armourLocals = Array.FindAll(candidates, e => IsLocalStatEntry(e) && GetLocalStatKind(e) == 2);
                if (armourLocals.Length > 0) return armourLocals;

                // 글로벌 1개만 매칭되었는데, 그룹 내에 방어구 로컬(특정) 버전이 존재하는 경우 교체
                if (candidates.Length == 1 && !IsLocalStatEntry(candidates[0]) && allGroupEntries != null)
                {
                    string localTextKR = (candidates[0].Text ?? "") + "(특정)";
                    string localTextEN = (candidates[0].Text ?? "") + " (Local)";
                    var foundLocals = Array.FindAll(allGroupEntries, e =>
                        (e.Text == localTextKR || e.Text == localTextEN) && GetLocalStatKind(e) == 2);
                    if (foundLocals.Length > 0) return foundLocals;
                }

                // 무기 로컬(kind == 1)을 제거하고 글로벌 stat만 남김
                var nonWeaponLocals = Array.FindAll(candidates, e => !(IsLocalStatEntry(e) && GetLocalStatKind(e) == 1));
                if (nonWeaponLocals.Length > 0 && Array.Exists(nonWeaponLocals, e => !IsLocalStatEntry(e)))
                {
                    return Array.FindAll(nonWeaponLocals, e => !IsLocalStatEntry(e));
                }

                // 무기 로컬만 단독 매칭된 경우, 그룹 전체에서 글로벌 stat으로 대체
                if (allGroupEntries != null && candidates.Length > 0)
                {
                    string globalText = Regex.Replace(candidates[0].Text ?? "", @"\((특정|Local)\)$", "").Trim();
                    var foundGlobals = Array.FindAll(allGroupEntries, e => !IsLocalStatEntry(e) && (e.Text ?? "").Trim() == globalText);
                    if (foundGlobals.Length > 0) return foundGlobals;
                }

                return nonWeaponLocals.Length > 0 ? nonWeaponLocals : candidates;
            }

            return candidates;
        }
    }
}
