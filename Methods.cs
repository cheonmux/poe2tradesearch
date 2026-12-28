using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Poe2TradeSearch
{
    public partial class WinMain : Window
    {
        private void ResetControls()
        {
            tbLinksMin.Text = "";
            tbSocketMin.Text = "";
            tbLinksMax.Text = "";
            tbSocketMax.Text = "";
            tbLvMin.Text = "";
            tbLvMax.Text = "";
            tbQualityMin.Text = "";
            tbQualityMax.Text = "";
            tkDetail.Text = "";

            lbDPS.Content = "옵션";
            Synthesis.Content = "결합";

            cbRarity.Items.Clear();
            cbRarity.Items.Add("모두");
            cbRarity.Items.Add(mParserData.Rarity.Entries[0].Text[0]);
            cbRarity.Items.Add(mParserData.Rarity.Entries[1].Text[0]);
            cbRarity.Items.Add(mParserData.Rarity.Entries[2].Text[0]);
            cbRarity.Items.Add(mParserData.Rarity.Entries[3].Text[0]);

            cbAiiCheck.IsChecked = false;
            ckLv.IsChecked = false;
            ckQuality.IsChecked = false;
            ckSocket.IsChecked = false;
            ckUnidentify.IsChecked = false;
            Synthesis.IsChecked = false;

            cbInfluence1.SelectedIndex = 0;
            cbInfluence2.SelectedIndex = 0;
            cbInfluence1.BorderThickness = new Thickness(1);
            cbInfluence2.BorderThickness = new Thickness(1);

            cbCorrupt.SelectedIndex = 0;
            cbCorrupt.BorderThickness = new Thickness(1);
            cbCorrupt.FontWeight = FontWeights.Normal;
            cbCorrupt.Foreground = cbInfluence1.Foreground;

            cbOrbs.SelectionChanged -= CbOrbs_SelectionChanged;
            int exIdx = cbOrbs.Items.IndexOf("엑잘티드 오브");
            cbOrbs.SelectedIndex = exIdx >= 0 ? exIdx : 0;
            cbOrbs.SelectionChanged += CbOrbs_SelectionChanged;

            cbOrbs.FontWeight = FontWeights.Normal;
            cbSplinters.FontWeight = FontWeights.Normal;

            ckLv.Content = mParserData.Level.Text[0];
            ckLv.FontWeight = FontWeights.Normal;
            ckLv.Foreground = Synthesis.Foreground;
            ckLv.BorderBrush = Synthesis.BorderBrush;
            ckQuality.FontWeight = FontWeights.Normal;
            ckQuality.Foreground = Synthesis.Foreground;
            ckQuality.BorderBrush = Synthesis.BorderBrush;

            tabControl1.SelectedIndex = 0;
            cbPriceListCount.SelectedIndex = (int)Math.Ceiling(mConfigData.Options.SearchPriceCount / 20) - 1;
            tbPriceFilterMin.Text = mConfigData.Options.SearchPriceMin > 0 ? mConfigData.Options.SearchPriceMin.ToString() : "";

            for (int i = 0; i < 10; i++)
            {
                ((ComboBox)this.FindName("cbOpt" + i)).Items.Clear();
                // ((ComboBox)this.FindName("cbOpt" + i)).ItemsSource = new List<FilterEntrie>();
                ((ComboBox)this.FindName("cbOpt" + i)).DisplayMemberPath = "Name";
                ((ComboBox)this.FindName("cbOpt" + i)).SelectedValuePath = "Name";

                ((TextBox)this.FindName("tbOpt" + i)).Text = "";
                ((TextBox)this.FindName("tbOpt" + i)).Background = System.Windows.Application.Current.Resources["AppBackground"] as System.Windows.Media.Brush;
                ((TextBox)this.FindName("tbOpt" + i + "_0")).Text = "";
                ((TextBox)this.FindName("tbOpt" + i + "_1")).Text = "";
                ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsEnabled = true;
                ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked = false;
                ((TextBlock)this.FindName("tbOpt" + i + "_T")).Text = ""; // 등급 컬럼 초기화
                ((CheckBox)this.FindName("tbOpt" + i + "_3")).IsChecked = false;
                ((CheckBox)this.FindName("tbOpt" + i + "_3")).Visibility = Visibility.Hidden;
                SetFilterObjectColor(i, SystemColors.ActiveBorderBrush);
            }
        }

        private void SetFilterObjectColor(int index, System.Windows.Media.SolidColorBrush colorBrush)
        {
            ((Control)this.FindName("tbOpt" + index)).BorderBrush = colorBrush;
            ((Control)this.FindName("tbOpt" + index + "_0")).BorderBrush = colorBrush;
            ((Control)this.FindName("tbOpt" + index + "_1")).BorderBrush = colorBrush;
            ((Control)this.FindName("tbOpt" + index + "_2")).BorderBrush = colorBrush;
            ((Control)this.FindName("tbOpt" + index + "_3")).BorderBrush = colorBrush;
        }

        private void SetSearchButtonText(bool is_kor)
        {
            bool isExchange = bdExchange.Visibility == Visibility.Visible && (cbOrbs.SelectedIndex > 0 || cbSplinters.SelectedIndex > 0);
            btnSearch.Content = (is_kor ? "" : "글로벌 ") + "거래소에서 " + (isExchange ? "대량 " : "") + "찾기";
        }

        // 퀄 20 환산 시 물리·총 DPS의 최대 오차. 환산하지 않으면 0.
        private double mDpsSlack = 0;

        // 거래소 pdps/edps/dps와 같은 기준의 DPS. 반환: { 물리, 원소, 총(물리+원소+카오스) }
        // 거래소는 타락하지 않은 퀄리티 20% 미만 무기의 물리 피해를 퀄 20으로 환산해 검색한다.
        private double[] setDPS(string physical, string elemental, string chaos, string perSecond, string quality, bool corrupted)
        {
            double attacksPerSecond = StrToDouble(Regex.Replace(perSecond, "[^0-9.]", ""), 0);
            double qualityValue = StrToDouble(quality, 0);
            double physicalDamage = DamageToDPS(physical);
            bool toQuality20 = !corrupted && qualityValue < 20 && physicalDamage > 0;

            // 거래소는 반올림 전 값으로 환산한다. 표시값으로 환산하면 최소·최대 피해가 각각 1.1까지 어긋난다.
            mDpsSlack = toQuality20 ? 1.1 * attacksPerSecond : 0;
            if (toQuality20) physicalDamage *= 120 / (100 + qualityValue);

            double physicalDPS = physicalDamage / 2 * attacksPerSecond;
            double elementalDPS = DamageToDPS(elemental) / 2 * attacksPerSecond;
            double chaosDPS = DamageToDPS(chaos) / 2 * attacksPerSecond;
            double totalDPS = physicalDPS + elementalDPS + chaosDPS;

            int digits = toQuality20 ? 1 : 2;
            lbDPS.Content = "DPS: P." + Math.Round(physicalDPS, digits).ToString() +
                            " + E." + Math.Round(elementalDPS, digits).ToString() +
                            " = T." + Math.Round(totalDPS, digits).ToString() +
                            (toQuality20 ? " (퀄 20 기준)" : "");

            return new double[] { physicalDPS, elementalDPS, totalDPS };
        }

        /// <summary>
        /// 베이스명 → 카테고리. Parser.txt는 고정 목록이라 신규 베이스(예: 시간 셉터)가 빠져 있으므로,
        /// 없으면 자동 갱신되는 거래소 아이템 목록에서 찾는다.
        /// 장비 외에는 희귀도가 화폐/젬일 때만 해당 목록을 본다. 지도류는 카테고리 유무로 다른 처리 경로를 타므로 제외한다.
        /// </summary>
        private ParserDictionary FindCategory(string baseName, byte z, string rarityId)
        {
            if (string.IsNullOrEmpty(baseName)) return null;

            ParserDictionary known = Array.Find(mParserData.Category.Entries, x => x.Text[z] == baseName);
            if (known != null) return known;

            DataResult[] groups = mItemsData[z]?.Result;
            if (groups == null) return null;

            foreach (DataResult group in groups)
            {
                bool isEquipment = group.Id == "weapon" || group.Id == "armour" || group.Id == "accessory";
                bool isCurrencyOrGem = (group.Id == "currency" || group.Id == "gem") && group.Id == rarityId;
                if (!isEquipment && !isCurrencyOrGem) continue;
                if (group.Entries != null && Array.Exists(group.Entries, x => x.Type == baseName))
                    return new ParserDictionary { Id = group.Id, Key = group.Id, Text = new string[] { baseName, baseName } };
            }
            return null;
        }

        // 한/영 아이템 목록의 위치 대응표 (KO 위치 → EN 위치, 모르면 -1). 목록이 갱신되면 다시 만든다.
        private readonly Dictionary<string, int[]> mItemIndexMaps = new Dictionary<string, int[]>();
        private PoeData[] mItemIndexMapSource = null;

        /// <summary>
        /// 아이템 목록 위치를 반대 언어 목록의 위치로 바꾼다. 대응을 확신할 수 없으면 -1.
        /// </summary>
        private int ToOtherLangIndex(int cateIdx, int itemIdx, byte z)
        {
            if (cateIdx < 0 || itemIdx < 0) return -1;

            if (!ReferenceEquals(mItemIndexMapSource, mItemsData))
            {
                mItemIndexMaps.Clear();
                mItemIndexMapSource = mItemsData;
            }

            string groupId = mItemsData[z].Result[cateIdx].Id;
            int[] map;
            if (!mItemIndexMaps.TryGetValue(groupId, out map))
            {
                DataResult ko = Array.Find(mItemsData[0].Result, x => x.Id == groupId);
                DataResult en = Array.Find(mItemsData[1].Result, x => x.Id == groupId);
                map = BuildItemIndexMap(ko?.Entries, en?.Entries);
                mItemIndexMaps[groupId] = map;
            }

            if (z == 0) return itemIdx < map.Length ? map[itemIdx] : -1;
            return Array.IndexOf(map, itemIdx);
        }

        /// <summary>
        /// 영문은 다르지만 한글 번역이 같은 베이스(예: Tense/Taut Crossbow)는 한국 목록에서 하나로 합쳐져 뒤쪽 위치가 밀린다.
        /// 고유 아이템의 베이스와 화폐 ID로 확실한 짝(기준점)을 잡고, 그 사이는 밀린 양으로 채운다.
        /// </summary>
        private int[] BuildItemIndexMap(DataEntrie[] ko, DataEntrie[] en)
        {
            if (ko == null || en == null) return new int[0];

            int[] map = new int[ko.Length];
            for (int i = 0; i < map.Length; i++) map[i] = ko.Length == en.Length ? i : -1;
            if (ko.Length == en.Length) return map;

            List<int> koBase = new List<int>(), koUnique = new List<int>(), enBase = new List<int>(), enUnique = new List<int>();
            for (int i = 0; i < ko.Length; i++) (string.IsNullOrEmpty(ko[i].Name) ? koBase : koUnique).Add(i);
            for (int i = 0; i < en.Length; i++) (string.IsNullOrEmpty(en[i].Name) ? enBase : enUnique).Add(i);

            Dictionary<string, string> pairs = new Dictionary<string, string>(); // KO 베이스명 → EN 베이스명
            if (koUnique.Count == enUnique.Count)
            {
                for (int i = 0; i < koUnique.Count; i++)
                {
                    map[koUnique[i]] = enUnique[i];
                    pairs[ko[koUnique[i]].Type ?? ""] = en[enUnique[i]].Type ?? "";
                }
            }

            if (mStaticData[0]?.Result != null && mStaticData[1]?.Result != null)
            {
                Dictionary<string, string> enTextById = new Dictionary<string, string>();
                foreach (DataResult group in mStaticData[1].Result)
                    foreach (DataEntrie entry in group.Entries ?? new DataEntrie[0])
                        if (!string.IsNullOrEmpty(entry.Id)) enTextById[entry.Id] = entry.Text ?? "";
                foreach (DataResult group in mStaticData[0].Result)
                    foreach (DataEntrie entry in group.Entries ?? new DataEntrie[0])
                    {
                        string enText;
                        if (!string.IsNullOrEmpty(entry.Id) && !string.IsNullOrEmpty(entry.Text) && !pairs.ContainsKey(entry.Text)
                            && enTextById.TryGetValue(entry.Id, out enText)) pairs[entry.Text] = enText;
                    }
            }

            Dictionary<string, int> enPos = new Dictionary<string, int>();
            for (int i = 0; i < enBase.Count; i++) enPos[en[enBase[i]].Type ?? ""] = i;

            int prev = -1, prevOffset = 0;
            for (int i = 0; i <= koBase.Count; i++)
            {
                int offset;
                if (i == koBase.Count)
                {
                    offset = enBase.Count - koBase.Count;
                }
                else
                {
                    string enType;
                    int pos;
                    if (!pairs.TryGetValue(ko[koBase[i]].Type ?? "", out enType) || !enPos.TryGetValue(enType, out pos)) continue;
                    offset = pos - i;
                    map[koBase[i]] = enBase[pos];
                }
                FillBetweenAnchors(map, ko, en, koBase, enBase, prev + 1, i, prevOffset, offset);
                prev = i;
                prevOffset = offset;
            }

            return map;
        }

        // 기준점 사이 [from, to) 채우기. 양 끝의 밀린 양이 같으면 그대로, 1칸 차이면 이름 형태가 가장 잘 맞는 경계를 찾는다.
        // 경계 후보가 여럿이라 갈리는 항목은 엉뚱한 아이템으로 검색되지 않도록 -1로 둔다.
        private static void FillBetweenAnchors(int[] map, DataEntrie[] ko, DataEntrie[] en, List<int> koBase, List<int> enBase, int from, int to, int offset1, int offset2)
        {
            if (offset1 == offset2)
            {
                for (int i = from; i < to; i++)
                    if (i + offset1 >= 0 && i + offset1 < enBase.Count) map[koBase[i]] = enBase[i + offset1];
                return;
            }
            if (offset2 - offset1 != 1) return;

            Func<int, int, int> mismatch = (i, offset) =>
                i + offset < 0 || i + offset >= enBase.Count
                || BaseNameShape(ko[koBase[i]].Type) != BaseNameShape(en[enBase[i + offset]].Type) ? 1 : 0;

            int cost = 0;
            for (int i = from; i < to; i++) cost += mismatch(i, offset2);

            // cut 앞은 offset1, cut부터는 offset2
            int best = cost, firstCut = from, lastCut = from;
            for (int cut = from + 1; cut <= to; cut++)
            {
                cost += mismatch(cut - 1, offset1) - mismatch(cut - 1, offset2);
                if (cost < best) { best = cost; firstCut = cut; lastCut = cut; }
                else if (cost == best) lastCut = cut;
            }

            for (int i = from; i < firstCut; i++) map[koBase[i]] = enBase[i + offset1];
            for (int i = lastCut; i < to; i++) map[koBase[i]] = enBase[i + offset2];
        }

        // 언어와 무관하게 비교할 수 있는 이름의 형태: 룬벼림/룬숙련 접두, 끝의 로마 숫자(젬 단계).
        private static string BaseNameShape(string type)
        {
            string name = type ?? "";
            if (name.StartsWith("룬벼림 ") || name.StartsWith("Runeforged ")) return "forged";
            if (name.StartsWith("룬숙련 ") || name.StartsWith("Runemastered ")) return "mastered";
            return Regex.Match(name, @" (I{1,3}|IV|V)$").Value;
        }

        // "최저값"에서 "정확히"로 바꿀 때 실제 수치를 되찾기 위한 원문
        private string mLastItemText = "";
        private bool mParsedWithMinTier = false;

        // "정확히"를 끌 때 되돌릴 행별 원래 상태
        private sealed class ExactRowState
        {
            internal string Max;
            internal int TypeIndex;      // 바꾸기 전 옵션 종류
            internal int ExactTypeIndex; // "정확히"가 고른 종류. 그 뒤 사용자가 바꿨으면 되돌리지 않는다.
            internal bool? TotalResistance;
            internal string ExactMax;    // 자동으로 채운 최대값. 칸의 값이 이와 다르면 사용자가 고친 것이다.
        }
        private readonly ExactRowState[] mExactRows = new ExactRowState[10];
        private bool mExactUpdating = false; // 코드가 ckExact를 바꾸는 중 (토글 처리 생략)
        private bool mSkipAutoSearch = false; // 다시 파싱만 하고 검색은 하지 않는다

        private void SetExactChecked(bool value)
        {
            mExactUpdating = true;
            try { ckExact.IsChecked = value; }
            finally { mExactUpdating = false; }
        }

        // DPS 최솟값은 내림한 값이라 최댓값을 1 올려야 자기 자신이 포함된다. 퀄 20으로 환산했으면 오차만큼 더 넓힌다.
        // 유사(pseudo)는 다른 옵션까지 더한 총합이라 이 줄의 수치로 상한을 두지 않는다.
        private string GetExactMax(ComboBox cbOpt, string minText)
        {
            string id = (cbOpt.SelectedItem as FilterEntrie)?.ID ?? "";
            if (minText == "" || id.StartsWith("pseudo.")) return "";
            if (!id.StartsWith("equip.")) return minText;
            double slack = id == "equip.edps" ? 0 : Math.Ceiling(mDpsSlack * 2);
            return (StrToDouble(minText) + 1 + slack).ToString();
        }

        // "정확히"가 켜진 동안 최소값이나 옵션 종류를 바꾸면 최대값도 맞춘다. 직접 고친 최대값은 그대로 둔다.
        private void AttachExactRowHandlers()
        {
            for (int i = 0; i < mExactRows.Length; i++)
            {
                int row = i;
                ComboBox cbOpt = (ComboBox)this.FindName("cbOpt" + i);
                TextBox tbMin = (TextBox)this.FindName("tbOpt" + i + "_0");
                TextBox tbMax = (TextBox)this.FindName("tbOpt" + i + "_1");

                Action sync = () =>
                {
                    ExactRowState state = mExactRows[row];
                    if (state == null || tbMax.Text != state.ExactMax) return;
                    tbMax.Text = state.ExactMax = GetExactMax(cbOpt, tbMin.Text.Trim());
                };
                tbMin.TextChanged += (s, e) => sync();
                cbOpt.SelectionChanged += (s, e) => sync();
            }
        }

        /// <summary>
        /// 옵션 행의 최대값을 최소값과 같게 채우거나(on) 원래대로 되돌린다(off).
        /// </summary>
        private void ApplyExactRows(bool on)
        {
            for (int i = 0; i < mExactRows.Length; i++)
            {
                ComboBox cbOpt = (ComboBox)this.FindName("cbOpt" + i);
                TextBox tbMax = (TextBox)this.FindName("tbOpt" + i + "_1");
                CheckBox ckTotalRes = (CheckBox)this.FindName("tbOpt" + i + "_3");

                if (!on)
                {
                    ExactRowState saved = mExactRows[i];
                    mExactRows[i] = null;
                    if (saved == null) continue;
                    tbMax.Text = saved.Max;
                    if (cbOpt.SelectedIndex == saved.ExactTypeIndex && saved.TypeIndex < cbOpt.Items.Count) cbOpt.SelectedIndex = saved.TypeIndex;
                    ckTotalRes.IsChecked = saved.TotalResistance;
                    continue;
                }

                string minText = ((TextBox)this.FindName("tbOpt" + i + "_0")).Text.Trim();
                if (mExactRows[i] != null || cbOpt.SelectedIndex < 0 || minText == "") continue;

                ExactRowState state = new ExactRowState { Max = tbMax.Text, TypeIndex = cbOpt.SelectedIndex, TotalResistance = ckTotalRes.IsChecked };

                // 유사(pseudo)와 저항 합산은 고정·증강 옵션까지 더한 총합이라 이 줄의 수치와 다를 수 있다 → 실제 옵션으로 검색.
                ckTotalRes.IsChecked = false;
                if (((FilterEntrie)cbOpt.SelectedItem).ID.StartsWith("pseudo."))
                {
                    int real = -1;
                    for (int n = 0; n < cbOpt.Items.Count; n++)
                    {
                        string id = ((FilterEntrie)cbOpt.Items[n]).ID;
                        if (id.StartsWith("explicit.")) { real = n; break; }
                        if (real == -1 && !id.StartsWith("pseudo.")) real = n;
                    }
                    if (real > -1) cbOpt.SelectedIndex = real;
                }
                state.ExactTypeIndex = cbOpt.SelectedIndex;
                mExactRows[i] = state;
                tbMax.Text = state.ExactMax = GetExactMax(cbOpt, minText);
            }
        }

        /// <summary>
        /// 같은 stat이 여러 줄이면(예: 정확도 218 + 60) 거래소에는 합계(278)로 저장된다.
        /// 정확히 검색에서는 체크하지 않은 줄까지 더해 한 조건으로 만든다.
        /// </summary>
        private static void MergeSameStats(List<Itemfilter> filters)
        {
            for (int i = 0; i < filters.Count; i++)
            {
                Itemfilter target = filters[i];
                if (target.disabled || target.min == 99999) continue;

                for (int j = 0; j < filters.Count; j++)
                {
                    Itemfilter other = filters[j];
                    if (i == j || other.id != target.id || other.min == 99999) continue;
                    target.min += other.min;
                    if (target.max != 99999) target.max = other.max == 99999 ? 99999 : target.max + other.max;
                    other.disabled = true;
                    other.min = other.max = 99999; // 다시 더해지지 않게
                }
            }
        }

        // 현재 아이템의 거래소 세부 종류(예: "weapon.twosword"). 유형 검색을 쓸 수 없으면 "".
        private string mItemTypeOption = "";

        private void ItemTextParser(string itemText, bool isWinShow = true)
        {
            string item_category = "";
            string item_name = "";
            string item_type = "";
            string item_rarity = "";
            ParserData PS = mParserData;

            try
            {
                string itemTextNorm = (itemText ?? "").Replace("\r\n", "\n");
                string[] asData = itemTextNorm.Trim().Split(new string[] { "--------" }, StringSplitOptions.None);

                if (asData.Length > 1 && (asData[0].IndexOf(PS.Category.Text[0] + ": ") == 0 || asData[0].IndexOf(PS.Category.Text[1] + ": ") == 0))
                {
                    byte z = (byte)(asData[0].IndexOf(PS.Category.Text[0] + ": ") == 0 ? 0 : 1);
                    // 서버는 항상 한국(0) 고정

                    // 새 아이템은 항상 평소 조건으로 시작한다 (켜 둔 채 잊으면 매물이 없는 것으로 오해하기 쉽다).
                    // ResetControls가 칸을 비우기 전에 행 상태부터 지운다.
                    Array.Clear(mExactRows, 0, mExactRows.Length);
                    SetExactChecked(false);
                    ResetControls();
                    mLastItemText = itemText;
                    mParsedWithMinTier = ckMinTier.IsChecked == true;
                    mItemBaseName = new ItemBaseName();
                    mItemBaseName.LangType = z;

                    string[] asOpt = asData[0].Trim().Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);

                    item_category = asOpt[0].Split(':')[1].Trim();
                    item_rarity = asOpt[1].Split(':')[1].Trim();

                    item_name = Regex.Replace(asOpt[2] ?? "", @"<<set:[A-Z]+>>", "");
                    if (asOpt.Length > 3 && asOpt[3] != "")
                    {
                        item_type = Regex.Replace(asOpt[3] ?? "", @"<<set:[A-Z]+>>", "");
                    }
                    else
                    {
                        item_type = item_name;
                        item_name = "";
                    }

                    ParserDictionary rarity = Array.Find(PS.Rarity.Entries, x => x.Text[z] == item_rarity);
                    string rarity_id = rarity != null ? rarity.Id : "";

                    ParserDictionary category = FindCategory(item_type, z, rarity_id) ?? FindCategory(item_name, z, rarity_id);

                    // 마법(magic) 아이템은 이름이 "접두 + 베이스 + 접미"라 풀네임으론 category 매칭 실패.
                    // 일반(normal)도 "특출난" 등 품질 접두가 붙어 풀네임 매칭 실패할 수 있음.
                    // 접미(" - "/" of ")를 떼고 접두 토큰을 앞에서 하나씩 벗기며 베이스로 재매칭한다.
                    if (category == null && (rarity_id == "magic" || rarity_id == "normal"))
                    {
                        string baseName = item_type.Split(new string[] { z == 1 ? " of " : " - " }, StringSplitOptions.None)[0].Trim();
                        string[] toks = baseName.Split(' ');
                        for (int i = 0; i < toks.Length && category == null; i++)
                        {
                            string cand = string.Join(" ", toks, i, toks.Length - i);
                            category = FindCategory(cand, z, rarity_id);
                        }
                    }

                    string[] cate_ids = category != null ? category.Id.Split('.') : new string[] { "" };

                    item_rarity = rarity != null ? rarity.Text[0] : item_rarity;

                    int k = 0, baki = 0;
                    string currentTier = "";
                    bool is_prophecy = false;
                    int prefixCount = 0, suffixCount = 0;
                    string currentSectionType = "explicit"; // 현재 { } 헤더 기반 섹션 타입

                    List<Itemfilter> itemfilters = new List<Itemfilter>();
                    List<KeyValuePair<string, double>> waystoneProps = new List<KeyValuePair<string, double>>(); // (클립보드 라벨, 값)

                    Dictionary<string, string> lItemOption = new Dictionary<string, string>()
                    {
                        { PS.Quality.Text[z], "" }, { PS.Level.Text[z], "" }, { PS.ItemLevel.Text[z], "" }, { PS.TalismanTier.Text[z], "" }, { PS.MapTier.Text[z], "" },
                        { PS.Sockets.Text[z], "" }, { PS.PhysicalDamage.Text[z], "" }, { PS.ElementalDamage.Text[z], "" }, { PS.ChaosDamage.Text[z], "" },
                        { PS.AttacksPerSecond.Text[z], "" }, { PS.ShaperItem.Text[z], "" }, { PS.ElderItem.Text[z], "" }, { PS.CrusaderItem.Text[z], "" },
                        { PS.RedeemerItem.Text[z], "" }, { PS.HunterItem.Text[z], "" }, { PS.WarlordItem.Text[z], "" }, { PS.SynthesisedItem.Text[z], "" },
                        { PS.Corrupted.Text[z], "" }, { PS.Unidentified.Text[z], "" }, { PS.MonsterGenus.Text[z], "" }, { PS.MonsterGroup.Text[z], "" },
                        { PS.Vaal.Text[z] + " " + item_type, "" }
                    };
                    string twiceCorruptedKey = z == 1 ? "Twice Corrupted" : "두 번 타락";
                    lItemOption[twiceCorruptedKey] = "";

                    // ── 1) mod 구획 파싱: "--------" 구획별 라인 → 옵션 dict + 필터 UI + itemfilters ──
                    void ParseModSections()
                    {
                    for (int i = 1; i < asData.Length; i++)
                    {
                        currentTier = ""; // Reset tier for each section
                        asOpt = asData[i].Trim().Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);

                        // POE2: 같은 섹션에 메타정보+옵션이 함께 있을 수 있으므로 먼저 전체 스캔
                        foreach (string line in asOpt)
                        {
                            if (System.Text.RegularExpressions.Regex.IsMatch(line.Trim(), @"^\{.*접두어")) prefixCount++;
                            else if (System.Text.RegularExpressions.Regex.IsMatch(line.Trim(), @"^\{.*접미어")) suffixCount++;
                            if (line.Trim() == "" || line.Trim().StartsWith("{")) continue;
                            if (line.IndexOf("(rune)") > -1) continue;
                            string[] preTmp = Regex.Replace(line, @" \([\w\s]+\)\: ", ": ").Split(':');
                            if (preTmp.Length > 1)
                            {
                                string pKey = preTmp[0].Trim();
                                string elemDmgKey = PS.ElementalDamage.Text[z];
                                if (pKey == "화염 피해" || pKey == "냉기 피해" || pKey == "번개 피해" ||
                                    pKey == "Fire Damage" || pKey == "Cold Damage" || pKey == "Lightning Damage" ||
                                    pKey == elemDmgKey)
                                {
                                    string val = preTmp[1].Trim();
                                    if (string.IsNullOrEmpty(lItemOption[elemDmgKey]))
                                        lItemOption[elemDmgKey] = val;
                                    else if (!lItemOption[elemDmgKey].Contains(val))
                                        lItemOption[elemDmgKey] += ", " + val;
                                }
                                else if (lItemOption.ContainsKey(pKey) && lItemOption[pKey] == "")
                                    lItemOption[pKey] = preTmp[1].Trim();
                            }
                            else if (lItemOption.ContainsKey(preTmp[0]) && lItemOption[preTmp[0]] == "")
                                lItemOption[preTmp[0]] = "_TRUE_";
                        }

                        for (int j = 0; j < asOpt.Length; j++)
                        {
                            if (asOpt[j].Trim() == "") continue;
                            if (asOpt[j].Trim().StartsWith("{"))
                            {
                                string hdr = asOpt[j].Trim();
                                if (hdr == "{ 향상 }") currentSectionType = "enchant";
                                else if (hdr.StartsWith("{ 고정 속성 부여")) currentSectionType = "implicit";
                                else currentSectionType = "explicit"; // 고유/접두어/접미어 등 나머지는 모두 explicit

                                // Extract tier if present (e.g. "(등급: 6)" or "(Tier: 6)")
                                Match mTier = Regex.Match(hdr, @"\((?:등급|Tier):\s*(\d+)\)", RegexOptions.IgnoreCase);
                                if (mTier.Success)
                                {
                                    currentTier = "T" + mTier.Groups[1].Value;
                                }
                                else
                                {
                                    currentTier = "";
                                }
                                continue;
                            }
                            if (asOpt[j].IndexOf("(rune)") > -1) continue;

                            string optLine = Regex.Replace(asOpt[j], @"\s*—\s*변경이 불가능한 값$", "");

                            // 멀티라인 mod: 일부 stat은 거래소 데이터에 2~3줄로 저장됨.
                            // 다음 줄을 하나씩 붙여가며, 데이터에 존재하는 가장 긴 조합을 찾으면 병합.
                            {
                                string accum = optLine.Trim();
                                int consumed = 0; // 채택된, 추가 병합 줄 수 (가장 긴 일치)
                                // 데이터 최대 3줄이지만 여유로 최대 4줄까지 붙여본다.
                                // 중간 조합이 데이터에 없어도(3줄 stat은 앞2줄이 없음) 끝까지 시도.
                                for (int nj = j + 1; nj < asOpt.Length && nj - j <= 4; nj++)
                                {
                                    string nextTrim = asOpt[nj].Trim();
                                    if (nextTrim == "" || nextTrim.StartsWith("{")) break;
                                    accum = accum + "\n" + Regex.Replace(asOpt[nj], @"\s*—\s*변경이 불가능한 값$", "").Trim();
                                    // 색인 조회: accum(원문) 또는 candNorm(숫자→#)이 데이터에 존재하는지.
                                    // 색인 키는 숫자→# + 끝(접미)제거 + 소문자 → 두 형태 모두 같은 키로 귀결.
                                    bool exists = mFilterIndex[z] != null
                                        && mFilterIndex[z].ContainsKey(FilterIndexKey(accum));
                                    if (exists) consumed = nj - j; // 일치하면 여기까지 채택 (계속 더 길게도 시도)
                                }
                                if (consumed > 0)
                                {
                                    // 채택된 길이만큼만 다시 병합 (accum이 초과 병합됐을 수 있으므로 재구성)
                                    string merged = optLine.Trim();
                                    for (int m = 1; m <= consumed; m++)
                                        merged += "\n" + Regex.Replace(asOpt[j + m], @"\s*—\s*변경이 불가능한 값$", "").Trim();
                                    optLine = merged;
                                    j += consumed; // 병합한 줄들 건너뜀
                                }
                            }

                            // 최저값 검색: "41(39-42)" → "39", "+20%(18-24%)" → "+18%".
                            // 같은 등급(tier)의 최소 굴림값으로 검색. 부호(+/-) 및 % 기호를 보존하여 stat 매칭 유지.
                            // 범위 괄호가 없는 줄(일반 복사, 고정값 mod)은 매칭될 게 없어 그대로 통과.
                            if (ckMinTier.IsChecked == true)
                            {
                                optLine = Regex.Replace(optLine,
                                    @"([+-]?)[0-9]+(?:\.[0-9]+)?(%?)\s*\(\s*([+-]?[0-9]+(?:\.[0-9]+)?)(%?)\s*-(?:[+-]?[0-9]+(?:\.[0-9]+)?)(?:%|\s)*\)",
                                    m =>
                                    {
                                        string sign = m.Groups[1].Value;
                                        string pct1 = m.Groups[2].Value;
                                        string minVal = m.Groups[3].Value;
                                        string pct2 = m.Groups[4].Value;
                                        string s = (minVal.StartsWith("+") || minVal.StartsWith("-")) ? "" : sign;
                                        string p = (!string.IsNullOrEmpty(pct1) || !string.IsNullOrEmpty(pct2)) ? "%" : "";
                                        return s + minVal + p;
                                    });
                            }

                            string[] asTmp = Regex.Replace(optLine, @" \([\w\s]+\)\: ", ": ").Split(':');
                            string asKey = asTmp[0].Trim();
                            string elemDmgKeyOpt = PS.ElementalDamage.Text[z];
                            if (asTmp.Length > 1 && (asKey == "화염 피해" || asKey == "냉기 피해" || asKey == "번개 피해" ||
                                asKey == "Fire Damage" || asKey == "Cold Damage" || asKey == "Lightning Damage" ||
                                asKey == elemDmgKeyOpt))
                            {
                                string val = asTmp[1].Trim();
                                if (string.IsNullOrEmpty(lItemOption[elemDmgKeyOpt]))
                                    lItemOption[elemDmgKeyOpt] = val;
                                else if (!lItemOption[elemDmgKeyOpt].Contains(val))
                                    lItemOption[elemDmgKeyOpt] += ", " + val;
                            }
                            else if (lItemOption.ContainsKey(asKey))
                            {
                                if (lItemOption[asKey] == "")
                                    lItemOption[asKey] = asTmp.Length > 1 ? asTmp[1].Trim() : "_TRUE_";
                            }
                            else if (cate_ids[0] == "map" && asTmp.Length > 1 && RS.lWaystoneProperty.ContainsKey(asKey))
                            {
                                // 경로석 상단 속성은 아이템 레벨보다 앞 구획이라 stat 매칭을 못 탐 → map_filters 행으로 따로 추가.
                                // 행은 mod 뒤에 붙인다(AddWaystonePropertyRows): 먼저 붙이면 10줄 한도에 mod가 잘린다.
                                Match mVal = Regex.Match(asTmp[1], @"[+-]?[0-9]+(?:\.[0-9]+)?");
                                double val = mVal.Success ? StrToDouble(mVal.Value, 99999) : 99999;
                                waystoneProps.Add(new KeyValuePair<string, double>(asKey, val));
                            }
                            else
                            {
                                if (!is_prophecy && PS.ProphecyItem?.Text != null && asTmp[0].IndexOf(PS.ProphecyItem.Text[z]) == 0)
                                    is_prophecy = true;
                                else if (lItemOption[PS.ItemLevel.Text[z]] != "" && k < 10)
                                {
                                    double min = 99999, max = 99999;
                                    bool resistance = false;
                                    bool crafted = optLine.IndexOf("(crafted)") > -1;

                                    // "감소"/"감폭"으로 끝나는 mod는 거래소에 "증가"/"증폭"(음수)으로만 존재 → 바꾸고 값 음수화.
                                    bool wasDecrease = false;
                                    // 거래소 문구에는 마릿수가 없다("처음으로 발굴되는 룬 몬스터가 희귀 몬스터") → 숫자를 떼고 맞춘다.
                                    string optMatch = Regex.Replace(optLine,
                                        @"(처음으로 발굴되는 룬 몬스터)\s*[0-9]+(?:\([0-9]+-[0-9]+\))?마리가", "$1가");
                                    if (Regex.IsMatch(optMatch, @"감소$"))
                                    {
                                        wasDecrease = true;
                                        optMatch = Regex.Replace(optMatch, @"감소$", "증가");
                                    }
                                    else if (Regex.IsMatch(optMatch, @"감폭$"))
                                    {
                                        wasDecrease = true;
                                        optMatch = Regex.Replace(optMatch, @"감폭$", "증폭");
                                    }

                                    string valLine = Regex.Replace(optMatch, @" \([a-zA-Z]+\)", "");
                                    valLine = Regex.Replace(valLine, @"\([+-]?[0-9]+\.?[0-9]*-[+-]?[0-9]+\.?[0-9]*\)", "");
                                    // "금(자수정-토파즈)의 유산", "영원한 젊음()" 같은 텍스트 선택지/빈 괄호 제거.
                                    valLine = Regex.Replace(valLine, @"\([^()0-9]*\)", "");
                                    string input = Regex.Escape(Regex.Replace(valLine, @"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+", "#"));
                                    input = Regex.Replace(input, @"\\#", "[+-]?([0-9]+\\.[0-9]+|[0-9]+|\\#)");

                                    bool local_exists = false;
                                    DataEntrie filter = null;
                                    // 끝에 카테고리 접미(호신부)/(플라스크)/(특정) 등을 선택적으로 허용.
                                    Regex rgx = new Regex("^" + input + @"(\([^()]+\))?$", RegexOptions.IgnoreCase);

                                    // 색인으로 후보 DataResult만 추림: input을 색인 키로 변환해 조회.
                                    string lookupKey = FilterIndexKey(optMatch);
                                    var candResults = new List<DataResult>();
                                    if (mFilterIndex[z] != null && mFilterIndex[z].TryGetValue(lookupKey, out var candList))
                                    {
                                        foreach (FilterIndexEntry fe in candList)
                                            if (!candResults.Contains(fe.Result)) candResults.Add(fe.Result);
                                    }
                                    foreach (DataResult data_result in candResults)
                                    {
                                        // 데이터 텍스트의 고정 숫자("1회 추가")도 #자리로 취급해 매칭.
                                        DataEntrie[] entries = Array.FindAll(data_result.Entries, x =>
                                            rgx.IsMatch(x.Text) || rgx.IsMatch(Regex.Replace(x.Text, @"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+", "#")));

                                        bool isQuiver = item_category == "화살통" || item_category == "Quiver"
                                                        || item_type.EndsWith("화살통") || item_type.EndsWith("Quiver");
                                        // POE2 규칙 기반 특정(로컬) vs 글로벌 stat 선별
                                        entries = ResolveStatEntriesForCategory(entries, data_result.Entries, cate_ids[0], isQuiver);
                                        if (Array.Exists(entries, e => IsLocalStatEntry(e)))
                                        {
                                            local_exists = true;
                                        }

                                        if (entries.Length > 0)
                                        {
                                            Array.Sort(entries, delegate (DataEntrie entrie1, DataEntrie entrie2)
                                            {
                                                return (entrie2.Part ?? "").CompareTo(entrie1.Part ?? "");
                                            });

                                            MatchCollection matches1 = Regex.Matches(valLine, @"[-]?[0-9]+\.[0-9]+|[-]?[0-9]+");

                                            // 고정 숫자만 다른 옵션("민첩 10당"과 "민첩 20당")은 후보에 함께 들어온다.
                                            // 고정 숫자까지 같은 후보가 있으면 그것만 남긴다. 없으면 기존처럼 첫 후보를 쓴다.
                                            DataEntrie[] sameNumbers = Array.FindAll(entries, e => HasSameFixedNumbers(e.Text, matches1));
                                            if (sameNumbers.Length > 0) entries = sameNumbers;

                                            foreach (DataEntrie entrie in entries)
                                            {
                                                int idxMin = 0, idxMax = 0;
                                                bool isMin = false, isMax = false;
                                                bool isBreak = true;

                                                MatchCollection matches2 = Regex.Matches(entrie.Text, @"[-]?[0-9]+\.[0-9]+|[-]?[0-9]+|#");

                                                for (int t = 0; t < matches2.Count; t++)
                                                {
                                                    if (matches2[t].Value == "#")
                                                    {
                                                        if (!isMin)
                                                        {
                                                            isMin = true;
                                                            idxMin = t;
                                                        }
                                                        else if (!isMax)
                                                        {
                                                            isMax = true;
                                                            idxMax = t;
                                                        }
                                                    }
                                                    else if (t >= matches1.Count || matches1[t].Value != matches2[t].Value)
                                                    {
                                                        if (t >= matches1.Count)
                                                        {
                                                            isBreak = false;
                                                            break;
                                                        }
                                                    }
                                                }

                                                if (isBreak)
                                                {
                                                    ((ComboBox)this.FindName("cbOpt" + k)).Items.Add(new FilterEntrie(entrie.Id, data_result.Label));

                                                    if (filter == null)
                                                    {
                                                        string[] id_split = entrie.Id.Split('.');
                                                        resistance = id_split.Length == 2 && RS.lResistance.ContainsKey(id_split[1]);
                                                        filter = entrie;

                                                        MatchCollection matches = matches1;
                                                        min = isMin && matches.Count > idxMin ? StrToDouble(((Match)matches[idxMin]).Value, 99999) : 99999;
                                                        max = isMax && idxMin < idxMax && matches.Count > idxMax ? StrToDouble(((Match)matches[idxMax]).Value, 99999) : 99999;

                                                        // "감소" mod는 거래소에 "증가"(음수)로 존재 → 추출한 값을 음수로.
                                                        if (wasDecrease)
                                                        {
                                                            if (min != 99999) min = -min;
                                                            if (max != 99999) max = -max;
                                                        }
                                                    }
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                    if (filter != null)
                                    {
                                        // FindName은 WPF 네임스코프를 매번 뒤지는 비싼 호출 → mod마다 컨트롤별 1회만 찾아 재사용.
                                        // (이전엔 cbOpt를 15회+ 호출해 옵션 많은 레어템에서 ~800ms 소요. docs/ctrlc-freeze-parsing-perf.md)
                                        ComboBox cbOpt = (ComboBox)this.FindName("cbOpt" + k);
                                        CheckBox chkRes = (CheckBox)this.FindName("tbOpt" + k + "_3");

                                        cbOpt.SelectedValue = RS.lFilterType["crafted"];
                                        int selidx = cbOpt.SelectedIndex;

                                        if (crafted && selidx > -1)
                                        {
                                            SetFilterObjectColor(k, System.Windows.Media.Brushes.Blue);
                                            cbOpt.SelectedIndex = selidx;
                                        }
                                        else
                                        {
                                            cbOpt.SelectedValue = RS.lFilterType["pseudo"];
                                            selidx = cbOpt.SelectedIndex;

                                            if (selidx == -1 && cbOpt.Items.Count > 0)
                                            {
                                                FilterEntrie filterEntrie = (FilterEntrie)cbOpt.Items[0];
                                                string[] id_split = filterEntrie.ID.Split('.');
                                                if (id_split.Length == 2 && RS.lPseudo.ContainsKey(id_split[1]))
                                                {
                                                    cbOpt.Items.Add(new FilterEntrie("pseudo." + RS.lPseudo[id_split[1]], RS.lFilterType["pseudo"]));
                                                }
                                            }

                                            selidx = cbOpt.Items.Count == 1 ? 0 : -1;

                                            // 인첸트, 제작은 다른 곳에서 다시 체크함
                                            string[] tmps = { !local_exists && mConfigData.Options.AutoSelectPseudo ? "pseudo" : "explicit", "explicit", "fractured" };
                                            foreach (string tmp in tmps)
                                            {
                                                cbOpt.SelectedValue = RS.lFilterType[tmp];
                                                if (cbOpt.SelectedIndex > -1)
                                                {
                                                    selidx = cbOpt.SelectedIndex;
                                                    break;
                                                }
                                            }

                                            cbOpt.SelectedIndex = selidx;
                                        }

                                        if (i != baki)
                                        {
                                            baki = i;
                                        }
                                        ((TextBox)this.FindName("tbOpt" + k)).Text = filter.Text;
                                        chkRes.Visibility = resistance ? Visibility.Visible : Visibility.Hidden;
                                        if (chkRes.Visibility == Visibility.Visible && mConfigData.Options.AutoCheckTotalres)
                                            chkRes.IsChecked = true;

                                        if (min != 99999 && max != 99999)
                                        {
                                            if (filter.Text.IndexOf("#~#") > -1)
                                            {
                                                min += max;
                                                min = Math.Truncate(min / 2 * 10) / 10;
                                                max = 99999;
                                            }
                                        }
                                        else if (min != 99999 || max != 99999)
                                        {
                                            string[] split = filter.Id.Split('.');
                                            bool defMaxPosition = split.Length == 2 && RS.lDefaultPosition.ContainsKey(split[1]);
                                            // 단일값 위치 결정: 추출값은 항상 min에 들어옴(라인 429). 아래 조건이면 max로 옮김.
                                            // 음수값도 min에 그대로 둔다(사용자 확인): "이 값 이상" = 음수 페널티 검색에 더 정확.
                                            // lDefaultPosition 등록 stat만 양수→max(이하)로 전환. 상세: docs/negative-value-min-max.md
                                            if (defMaxPosition && min > 0 && max == 99999)
                                            {
                                                max = min;
                                                min = 99999;
                                            }
                                        }

                                        ((TextBox)this.FindName("tbOpt" + k + "_0")).Text = min == 99999 ? "" : min.ToString();
                                        ((TextBox)this.FindName("tbOpt" + k + "_1")).Text = max == 99999 ? "" : max.ToString();
                                        // 등급(Tier) 표시: 체크박스(_2) 오른쪽 별도 컬럼 TextBlock(_T)에.
                                        ((TextBlock)this.FindName("tbOpt" + k + "_T")).Text = currentTier;

                                        Itemfilter itemfilter = new Itemfilter
                                        {
                                            id = currentSectionType,
                                            text = filter.Text,
                                            max = max,
                                            min = min,
                                            disabled = true
                                        };

                                        itemfilters.Add(itemfilter);

                                        k++;
                                    }
                                }
                            }
                        }
                    }
                    }
                    ParseModSections();

                    // ── 1-1) 경로석 상단 속성 행: mod를 다 채운 뒤 남는 자리에만 ──
                    void AddWaystonePropertyRows()
                    {
                    foreach (KeyValuePair<string, double> prop in waystoneProps)
                    {
                        if (k >= 10) break;

                        ComboBox cbMap = (ComboBox)this.FindName("cbOpt" + k);
                        cbMap.Items.Add(new FilterEntrie("map." + RS.lWaystoneProperty[prop.Key], "경로석"));
                        cbMap.SelectedIndex = 0;
                        ((TextBox)this.FindName("tbOpt" + k)).Text = prop.Key;
                        ((TextBox)this.FindName("tbOpt" + k + "_0")).Text = prop.Value == 99999 ? "" : prop.Value.ToString();
                        ((TextBox)this.FindName("tbOpt" + k + "_1")).Text = "";
                        ((CheckBox)this.FindName("tbOpt" + k + "_2")).IsChecked = true;

                        itemfilters.Add(new Itemfilter { id = "map", text = prop.Key, min = prop.Value, max = 99999, disabled = false });
                        k++;
                    }
                    }
                    AddWaystonePropertyRows();

                    // ── 2) 빈 접두어/접미어 슬롯 자동 추가 ──
                    // 희귀/마법 아이템: 빈 접두어/접미어 슬롯 자동 추가 (지도 제외)
                    // 희귀 장비는 최대 3개씩, 주얼은 최대 2개씩. 마법은 접두/접미 각 1개.
                    void AddEmptyAffixSlots()
                    {
                    if ((rarity_id == "rare" || rarity_id == "magic") && cate_ids[0] != "map" && k < 10)
                    {
                        int maxAffix = rarity_id == "magic" ? 1 : (cate_ids[0] == "jewel" ? 2 : 3);
                        int emptyPrefix = Math.Max(0, maxAffix - prefixCount);
                        int emptySuffix = Math.Max(0, maxAffix - suffixCount);

                        string[] emptyStats = {
                            "pseudo.pseudo_number_of_empty_prefix_mods",
                            "pseudo.pseudo_number_of_empty_suffix_mods"
                        };
                        int[] emptyCounts = { emptyPrefix, emptySuffix };
                        string[] emptyLabels = { "# 빈 접두어 속성 부여", "# 빈 접미어 속성 부여" };

                        for (int e = 0; e < 2 && k < 10; e++)
                        {
                            if (emptyCounts[e] > 0)
                            {
                                string pseudoLabel = RS.lFilterType.ContainsKey("pseudo") ? RS.lFilterType["pseudo"] : "유사";
                                ((ComboBox)this.FindName("cbOpt" + k)).Items.Add(new FilterEntrie(emptyStats[e], pseudoLabel));
                                ((ComboBox)this.FindName("cbOpt" + k)).SelectedIndex = 0;
                                ((TextBox)this.FindName("tbOpt" + k)).Text = emptyLabels[e];
                                ((TextBox)this.FindName("tbOpt" + k + "_0")).Text = emptyCounts[e].ToString();
                                ((TextBox)this.FindName("tbOpt" + k + "_1")).Text = "";
                                k++;
                            }
                        }
                    }
                    }
                    AddEmptyAffixSlots();

                    int alt_quality = 0;
                    bool is_blight = false;

                    /*
                    //if (is_map || is_currency) is_map_fragment = false;
                    */
                    bool is_map = cate_ids[0] == "map"; // || lItemOption[PS.MapTier.Text[z]] != "";
                    bool is_currency = rarity_id == "currency";
                    bool is_divinationCard = rarity_id == "card";
                    bool is_gem = rarity_id == "gem";
                    // 보조 젬(POE2 신규): "아이템 종류: 보조 젬". trade에 안 잡히고 poe.ninja(LineageSupportGems)에 시세 존재.
                    // → 이름(item_name)으로 ninja/static 매칭되면 화폐처럼 ninja 단일 시세 표시.
                    bool is_supportgem = is_gem && item_category == "보조 젬" && GetExchangeItem(z, item_name) != null;
                    bool is_vaal_gem = is_gem && lItemOption[PS.Vaal.Text[z] + " " + item_type] == "_TRUE_";
                    bool is_detail = is_gem || is_currency || is_divinationCard || is_prophecy;
                    bool is_unIdentify = lItemOption[PS.Unidentified.Text[z]] == "_TRUE_";
                    // 클립보드에 "미확인" 줄 있으면 미확인 체크박스 자동 체크
                    ckUnidentify.IsChecked = is_unIdentify;

                    if (lItemOption.ContainsKey(PS.Sockets.Text[z]) && lItemOption[PS.Sockets.Text[z]] != "")
                    {
                        // POE2: "홈: S S" 형식 — S 개수 = 소켓 수
                        string socket = lItemOption[PS.Sockets.Text[z]];
                        int sckcnt = Regex.Matches(socket, @"\bS\b").Count;
                        if (sckcnt == 0) sckcnt = socket.Trim().Split(new char[]{' '}, StringSplitOptions.RemoveEmptyEntries).Length;
                        tbSocketMin.Text = sckcnt.ToString();
                        tbLinksMin.Text = "";
                        // 홈은 자동 체크하지 않음 (개수만 칸에 채우고, 검색 포함은 사용자가 수동 선택).
                        ckSocket.IsChecked = false;
                    }

                    int item_idx = -1;
                    int cate_idx = category != null ? Array.FindIndex(mItemsData[z].Result, x => x.Id.Equals(category.Key)) : -1;

                    // ── 3) 카테고리/이름 확정: 예언·괴수·일반 분기 → mItemBaseName 채움 ──
                    void ResolveItemBaseName()
                    {
                    if (is_prophecy)
                    {
                        cate_ids = new string[] { "prophecy" };
                        item_rarity = Array.Find(PS.Category.Entries, x => x.Key == "prophecies").Text[z];
                        item_idx = Array.FindIndex(mItemsData[z].Result[cate_idx].Entries, x => x.Type == item_type);
                    }
                    else if (lItemOption[PS.MonsterGenus.Text[z]] != "" && lItemOption[PS.MonsterGroup.Text[z]] != "")
                    {
                        cate_ids = new string[] { "monster", "beast" };
                        cate_idx = Array.FindIndex(mItemsData[z].Result, x => x.Id.Equals("monsters"));
                        item_idx = Array.FindIndex(mItemsData[z].Result[cate_idx].Entries, x => x.Text == item_type);
                        item_rarity = Array.Find(PS.Category.Entries, x => x.Id == "monster.beast").Text[z];
                        item_type = z == 1 || item_idx == -1 ? item_type : mItemsData[1].Result[cate_idx].Entries[item_idx].Type;
                        item_idx = -1; // 야수는 영어로만 검색됨...
                    }
                    else if(cate_idx > -1)
                    {
                        DataResult data = mItemsData[z].Result[cate_idx];

                        if ((is_unIdentify || rarity_id == "normal") && item_type.Length > 4 && item_type.IndexOf(PS.Superior.Text[z] + " ") == 0)
                        {
                            item_type = item_type.Substring(z == 1 ? 9 : 3);
                        }
                        else if (rarity_id == "magic")
                        {
                            item_type = item_type.Split(new string[] { z == 1 ? " of " : " - " }, StringSplitOptions.None)[0].Trim();
                            // 경로석 마법: "산산조각의 경로석 (15등급) 감전의" 처럼 접두+접미가 모두 있으면 " - " 없이 붙음.
                            // "(숫자등급)" 뒤의 접미어만 제거해 "산산조각의 경로석 (15등급)"만 남긴다.
                            item_type = Regex.Replace(item_type, @"(\(\d+등급\))\s+\S+.*$", "$1").Trim();
                        }

                        if (is_gem)
                        {
                            for (int i = 0; i < PS.Gems.Entries.Length; i++)
                            {
                                int pos = item_type.IndexOf(PS.Gems.Entries[i].Text[z] + " ");
                                if (pos == 0)
                                {
                                    alt_quality = i + 1;
                                    item_type = item_type.Substring(PS.Gems.Entries[i].Text[z].Length + 1);
                                }
                            }

                            if (is_vaal_gem && lItemOption[PS.Corrupted.Text[z]] == "_TRUE_")
                            {
                                DataEntrie entries = Array.Find(data.Entries, x => x.Text.Equals(PS.Vaal.Text[z] + " " + item_type));
                                if (entries != null) item_type = entries.Type;
                            }
                        }
                        else if (is_map && item_type.Length > 5)
                        {
                            if (item_type.IndexOf(PS.Blighted.Text[z] + " ") == 0)
                            {
                                is_blight = true;
                                item_type = item_type.Substring(z == 1 ? 9 : 6);
                            }

                            if (item_type.Substring(0, z == 1 ? 7 : 4) == PS.Shaped.Text[z] + " ")
                                item_type = item_type.Substring(z == 1 ? 7 : 4);
                        }
                        else if (lItemOption[PS.SynthesisedItem.Text[z]] == "_TRUE_")
                        {
                            if (item_type.Substring(0, z == 1 ? 12 : 4) == PS.Synthesised.Text[z] + " ")
                                item_type = item_type.Substring(z == 1 ? 12 : 4);
                        }

                        // magic은 접두/접미, normal은 "특출난" 등 품질 접두를 앞에서 벗기며 베이스 재매칭.
                        if (!is_unIdentify && (rarity_id == "magic" || rarity_id == "normal"))
                        {
                            string[] tmp = item_type.Split(' ');

                            if (data != null && tmp.Length > 1)
                            {
                                for (int i = 0; i < tmp.Length - 1; i++)
                                {
                                    tmp[i] = "";
                                    string tmp2 = string.Join(" ", tmp).Trim();

                                    DataEntrie entries = Array.Find(data.Entries, x => x.Type.Equals(tmp2));
                                    if (entries != null)
                                    {
                                        item_type = entries.Type;
                                        break;
                                    }
                                }
                            }
                        }

                        item_idx = Array.FindIndex(mItemsData[z].Result[cate_idx].Entries, x => (x.Type == item_type && (rarity_id != "unique" || x.Name == item_name)));
                    }


                    // 한/영 목록은 길이가 다를 수 있어 같은 위치가 같은 아이템이 아니다. 짝을 모르면 원래 이름을 그대로 쓴다.
                    int other_idx = ToOtherLangIndex(cate_idx, item_idx, z);

                    mItemBaseName.Ids = cate_ids;
                    mItemBaseName.NameEN = z == 1 || other_idx == -1 || rarity_id != "unique" ? item_name : mItemsData[1].Result[cate_idx].Entries[other_idx].Name;
                    mItemBaseName.NameKR = z == 0 || other_idx == -1 || rarity_id != "unique" ? item_name : mItemsData[0].Result[cate_idx].Entries[other_idx].Name;
                    mItemBaseName.TypeEN = z == 1 || other_idx == -1 ? item_type : mItemsData[1].Result[cate_idx].Entries[other_idx].Type;
                    mItemBaseName.TypeKR = z == 0 || other_idx == -1 ? item_type : mItemsData[0].Result[cate_idx].Entries[other_idx].Type;
                    }
                    ResolveItemBaseName();

                    string item_quality = Regex.Replace(lItemOption[PS.Quality.Text[z]], "[^0-9]", "");
                    bool by_type = cate_ids.Length > 1 && (cate_ids[0] == "weapon" || cate_ids[0] == "armour" || cate_ids[0] == "accessory");

                    bool is_fragment = cate_ids.Length > 1 && cate_ids[1] == "fragment";

                    // ── 4) 필터 상세: 디테일 텍스트 or 자동체크/중복제거/DPS ──
                    void ApplyModFilterUi()
                    {
                    if (is_detail || is_fragment)
                    {
                        try
                        {
                            int i = is_fragment ? 1 : (is_gem ? 3 : 2);
                            tkDetail.Text = asData.Length > (i + 1) ? asData[i] + asData[i + 1] : asData[asData.Length - 1];

                            tkDetail.Text = Regex.Replace(
                                tkDetail.Text.Replace(PS.UnstackItems.Text[z], ""),
                                "<(uniqueitem|prophecy|divination|gemitem|magicitem|rareitem|whiteitem|corrupted|default|normal|augmented|size:[0-9]+)>",
                                ""
                            );
                        }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("디테일 텍스트 처리 실패: " + ex.Message); }
                    }
                    else
                    {
                        for (int i = 0; i < itemfilters.Count; i++)
                        {
                            Itemfilter ifilter = itemfilters[i];
                            bool isNonExplicit = ifilter.id == "implicit" || ifilter.id == "enchant";
                            // 서판 잔여 횟수는 항상 체크한다: 쓰던 서판의 싼 매물이 시세에 섞이지 않게.
                            bool isTabletUses = cate_ids[0] == "map" && ifilter.min != 99999
                                && (ifilter.text.Contains("잔여 사용 횟수") || Regex.IsMatch(ifilter.text, @"# uses? remaining", RegexOptions.IgnoreCase));

                            if (isNonExplicit)
                            {
                                SetFilterObjectColor(i, System.Windows.Media.Brushes.Blue);
                                ((ComboBox)this.FindName("cbOpt" + i)).SelectedValue = RS.lFilterType[ifilter.id];
                                if (((ComboBox)this.FindName("cbOpt" + i)).SelectedIndex == -1)
                                {
                                    SetFilterObjectColor(i, System.Windows.Media.Brushes.DarkRed);
                                    ((ComboBox)this.FindName("cbOpt" + i)).SelectedValue = RS.lFilterType["implicit"];
                                }

                                ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked = isTabletUses;
                                itemfilters[i].disabled = !isTabletUses;
                            }
                            else if (cate_ids[0] != "" && ((ComboBox)this.FindName("cbOpt" + i)).SelectedIndex > -1)
                            {
                                if ((string)((ComboBox)this.FindName("cbOpt" + i)).SelectedValue != RS.lFilterType["crafted"]
                                    && (isTabletUses || (mConfigData.Options.AutoCheckUnique && rarity_id == "unique")
                                    || (Array.Find(mParserData.Checked.Entries, x => {
                                        string cleanIfilterText = ifilter.text.Replace("(특정)", "").Replace(" (Local)", "").Trim();
                                        return (x.Text[z] == ifilter.text || x.Text[z] == cleanIfilterText) && x.Id.IndexOf(cate_ids[0] + "/") > -1;
                                    }) != null)))
                                {
                                    ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked = true;
                                    itemfilters[i].disabled = false;
                                }
                            }
                        }

                        // 장기는 중복 옵션 제거
                        if (cate_ids.Length > 1 && cate_ids[0] == "monster" && cate_ids[1] == "sample")
                        {
                            for (int i = 0; i < itemfilters.Count; i++)
                            {
                                string txt = ((TextBox)this.FindName("tbOpt" + i)).Text;
                                if (((CheckBox)this.FindName("tbOpt" + i + "_2")).IsEnabled == false) continue;
                                for (int j = 0; j < itemfilters.Count; j++)
                                {
                                    if (i == j) continue;
                                    if (((TextBox)this.FindName("tbOpt" + j)).Text == txt)
                                    {
                                        ((CheckBox)this.FindName("tbOpt" + j + "_2")).IsChecked = false;
                                        ((CheckBox)this.FindName("tbOpt" + j + "_2")).IsEnabled = false;
                                        itemfilters[j].disabled = true;
                                    }
                                }
                            }
                        }

                        if (!is_unIdentify && cate_ids[0] == "weapon")
                        {
                            double[] dps = setDPS(
                                    lItemOption[PS.PhysicalDamage.Text[z]], lItemOption[PS.ElementalDamage.Text[z]], lItemOption[PS.ChaosDamage.Text[z]],
                                    lItemOption[PS.AttacksPerSecond.Text[z]], item_quality,
                                    lItemOption[PS.Corrupted.Text[z]] == "_TRUE_" || lItemOption[twiceCorruptedKey] == "_TRUE_"
                                );

                            // DPS 행 (거래소 equipment_filters). 기본 미체크, 최솟값은 내림해서 자기 자신이 빠지지 않게.
                            string[] dpsIds = { "pdps", "edps", "dps" };
                            string[] dpsLabels = { "물리 DPS", "원소 DPS", "총 DPS" };
                            for (int d = 0; d < dpsIds.Length && k < 10; d++)
                            {
                                if (dps[d] <= 0) continue;
                                double dpsMin = Math.Max(0, Math.Floor(dps[d] - (dpsIds[d] == "edps" ? 0 : mDpsSlack)));

                                ComboBox cbDps = (ComboBox)this.FindName("cbOpt" + k);
                                cbDps.Items.Add(new FilterEntrie("equip." + dpsIds[d], "DPS"));
                                cbDps.SelectedIndex = 0;
                                ((TextBox)this.FindName("tbOpt" + k)).Text = dpsLabels[d];
                                ((TextBox)this.FindName("tbOpt" + k + "_0")).Text = dpsMin.ToString();
                                ((TextBox)this.FindName("tbOpt" + k + "_1")).Text = "";

                                itemfilters.Add(new Itemfilter { id = "equip", text = dpsLabels[d], min = dpsMin, max = 99999, disabled = true });
                                k++;
                            }
                        }
                    }
                    }
                    ApplyModFilterUi();

                    // ── 5) 이름/희귀도/교환·기타 UI 세팅 ──
                    void ApplyItemInfoUi()
                    {
                    cbName.SelectionChanged -= cbName_SelectionChanged;
                    cbName.Items.Clear();
                    cbName.Items.Add((Regex.Replace(mItemBaseName.NameKR, @"\([a-zA-Z\,\s']+\)$", "") + " " + Regex.Replace(mItemBaseName.TypeKR, @"\([a-zA-Z\,\s']+\)$", "")).Trim());
                    // 거래소 종류를 아는 장비만 유형 검색을 제공한다. 고유 아이템은 이름이 빠지면 의미가 없어 제외.
                    if (rarity_id == "unique" || !RS.lItemClass.TryGetValue(item_category.Replace(" ", ""), out mItemTypeOption))
                        mItemTypeOption = "";
                    if (mItemTypeOption != "")
                        cbName.Items.Add("아이템 유형으로 검색합니다 (" + item_category + ")");
                    cbName.SelectedIndex = 0;
                    if (mItemTypeOption != "" && (rarity_id == "magic" || rarity_id == "rare"))
                    {
                        string[] bys = (mConfigData.Options.AutoSelectByType ?? "").ToLower().Split(',');
                        if (Array.IndexOf(bys, mItemTypeOption.Split('.')[0]) > -1) cbName.SelectedIndex = 1;
                    }
                    cbName.SelectionChanged += cbName_SelectionChanged;

                    cbRarity.SelectedValue = item_rarity;
                    if (cbRarity.SelectedIndex == -1)
                    {
                        cbRarity.Items.Clear();
                        cbRarity.Items.Add(item_rarity);
                        cbRarity.SelectedIndex = 0;
                    }
                    else if ((string)cbRarity.SelectedValue == "normal")
                    {
                        cbRarity.SelectedIndex = 0;
                    }

                    bool Is_exchangeCurrency = ((cate_ids[0] == "currency" || item_category == "지도 조각") && GetExchangeItem(z, item_type) != null) || is_supportgem;
                    // 보조 젬도 ninja 시세 대상 → exchange UI 표시/활성 (일반 젬은 제외)
                    bdExchange.Visibility = (!is_gem || is_supportgem) && (is_detail || Is_exchangeCurrency) ? Visibility.Visible : Visibility.Hidden;
                    bdExchange.IsEnabled = Is_exchangeCurrency;

                    if (bdExchange.Visibility == Visibility.Hidden)
                    {
                        tbLvMin.Text = Regex.Replace(lItemOption[is_gem ? PS.Level.Text[z] : PS.ItemLevel.Text[z]], "[^0-9]", "");
                        tbQualityMin.Text = item_quality;

                        string[] Influences = { PS.ShaperItem.Text[z], PS.ElderItem.Text[z], PS.CrusaderItem.Text[z], PS.RedeemerItem.Text[z], PS.HunterItem.Text[z], PS.WarlordItem.Text[z] };
                        for (int i = 0; i < Influences.Length; i++)
                        {
                            if (lItemOption[Influences[i]] == "_TRUE_")
                                cbInfluence1.SelectedIndex = i + 1;
                        }

                        for (int i = 0; i < Influences.Length; i++)
                        {
                            if (cbInfluence1.SelectedIndex != (i + 1) && lItemOption[Influences[i]] == "_TRUE_")
                                cbInfluence2.SelectedIndex = i + 1;
                        }

                        if (lItemOption[PS.Corrupted.Text[z]] == "_TRUE_")
                        {
                            cbCorrupt.BorderThickness = new Thickness(2);
                            cbCorrupt.FontWeight = FontWeights.Bold;
                            cbCorrupt.Foreground = System.Windows.Media.Brushes.DarkRed;
                        }
                        else
                        {
                            cbCorrupt.SelectedIndex = 2; // 타락 없음 → "아니오" 자동 설정
                        }

                        Synthesis.IsChecked = (is_map && is_blight) || lItemOption[PS.SynthesisedItem.Text[z]] == "_TRUE_";

                        if (cbInfluence1.SelectedIndex > 0) cbInfluence1.BorderThickness = new Thickness(2);
                        if (cbInfluence2.SelectedIndex > 0) cbInfluence2.BorderThickness = new Thickness(2);

                        if (is_map)
                        {
                            tbLvMin.Text = tbLvMax.Text = lItemOption[PS.MapTier.Text[z]];
                            ckLv.Content = "등급";
                            ckLv.IsChecked = true;
                            Synthesis.Content = "역병";
                        }
                        else if (is_gem)
                        {
                            ckLv.IsChecked = lItemOption[PS.Level.Text[z]].IndexOf(" (" + PS.Max.Text[z]) > 0;
                            ckQuality.IsChecked = ckLv.IsChecked == true && item_quality != "" && int.Parse(item_quality) > 19;
                        }
                        else if (by_type || cate_ids[0] == "flask")
                        {
                            if (tbQualityMin.Text != "" && int.Parse(tbQualityMin.Text) > (cate_ids[0] == "accessory" ? 4 : 20))
                            {
                                ckQuality.FontWeight = FontWeights.Bold;
                                ckQuality.Foreground = System.Windows.Media.Brushes.DarkRed;
                                ckQuality.BorderBrush = System.Windows.Media.Brushes.DarkRed;
                            }

                            if (by_type)
                            {
                                if (tbLvMin.Text != "" && int.Parse(tbLvMin.Text) > 82)
                                {
                                    ckLv.FontWeight = FontWeights.Bold;
                                    ckLv.Foreground = System.Windows.Media.Brushes.DarkRed;
                                    ckLv.BorderBrush = System.Windows.Media.Brushes.DarkRed;
                                }

                                cbCorrupt.SelectedIndex = mConfigData.Options.AutoSelectCorrupt == "no" ? 2 : (mConfigData.Options.AutoSelectCorrupt == "yes" ? 1 : 0);
                            }
                        }
                    }
                    }
                    ApplyItemInfoUi();

                    bdDetail.Visibility = is_detail ? Visibility.Visible : Visibility.Hidden;

                    // ── 6) 검색 실행 + 시세 창 표시 ──
                    void StartSearchAndShow()
                    {
                    if (isWinShow || this.Visibility == Visibility.Visible)
                    {
                        // 시세 정보/건수 기본색 = 사용자 글자색(AppTextBoxText)
                        tkPriceInfo.Foreground = tkPriceCount.Foreground =
                            (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["AppTextBoxText"];

                        // 이전 아이템의 검색을 취소한다. 여기서 취소해야 자동검색이 꺼져 있어도 이전 시세가 새 아이템에 표시되지 않는다.
                        mPriceCts?.Cancel();
                        mLockUpdatePrice = false;

                        // 새 아이템 Ctrl+C → 이전 자동검색 타이머를 멈추고 무조건 새로 검색한다.
                        // (rate limit은 UpdatePrice 내 WaitForRateLimit가 보내기 전에 강제하므로 안전)
                        mAutoSearchTimer.Stop();
                        mAutoSearchTimerCount = 0;

                        // 이전 검색의 5초 자동 숨김 타이머도 멈춘다.
                        // (안 멈추면 새 결과가 뜨기 전에 창이 사라짐. RestartHideTimer가 새 결과 표시 후 다시 시작)
                        mHideTimer?.Stop();

                        if (mConfigData.Options.AutoSearchDelay > 0 && !mSkipAutoSearch)
                        {
                            if (bdExchange.Visibility == Visibility.Visible && cbOrbs.SelectedIndex >= 0 && mItemBaseName != null)
                            {
                                // 보조 젬은 이름(NameKR)으로 ninja 매칭, 일반 화폐는 TypeKR. NameKR 우선 폴백.
                                ParserDictionary ei1 = (!string.IsNullOrEmpty(mItemBaseName.NameKR) ? GetExchangeItem(0, mItemBaseName.NameKR) : null)
                                                       ?? GetExchangeItem(0, mItemBaseName.TypeKR);
                                ParserDictionary ei2 = GetExchangeItem(0, (string)cbOrbs.SelectedValue);
                                if (ei1 != null && ei2 != null)
                                    UpdatePriceThreadWorker(null, new string[] { ei1.Id, ei2.Id });
                                else
                                    UpdatePriceThreadWorker(GetItemOptions(), null);
                            }
                            else
                            {
                                UpdatePriceThreadWorker(GetItemOptions(), null);
                            }
                        }
                        else
                        {
                            liPrice.Items.Clear();
                            tkPriceCount.Text = "";
                            cbPriceListTotal.Text = "0/0 검색";
                            //tkPriceInfo.Foreground = tkPriceCount.Foreground = System.Windows.SystemColors.HighlightBrush;
                        }

                        SetSearchButtonText(RS.ServerLang == 0);
                        this.ShowActivated = false;
                        this.Visibility = Visibility.Visible;
                    }
                    }
                    StartSearchAndShow();
                }
            }
            catch (Exception ex)
            {
                Exception cur = ex;
                while (cur != null)
                {
                    AppLog.Write(string.Format("[PARSER] {0}: {1}\r\n{2}\r\n\r\n", cur.GetType().Name, cur.Message, cur.StackTrace));
                    cur = cur.InnerException;
                }
                ForegroundMessage(String.Format("{0} 에러:  {1}\r\n\r\n", ex.Source, ex.Message), "에러", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private ItemOption GetItemOptions()
        {
            ItemOption itemOption = new ItemOption();

            itemOption.Corrupt = (byte)cbCorrupt.SelectedIndex;
            itemOption.ChkSocket = ckSocket.IsChecked == true;
            itemOption.ChkQuality = ckQuality.IsChecked == true;
            itemOption.ChkUnidentify = ckUnidentify.IsChecked == true;
            itemOption.ChkLv = ckLv.IsChecked == true;
            itemOption.ByType = cbName.SelectedIndex == 1;

            itemOption.SocketMin = StrToDouble(tbSocketMin.Text, 99999);
            itemOption.SocketMax = StrToDouble(tbSocketMax.Text, 99999);
            itemOption.LinkMin = StrToDouble(tbLinksMin.Text, 99999);
            itemOption.LinkMax = StrToDouble(tbLinksMax.Text, 99999);
            itemOption.QualityMin = StrToDouble(tbQualityMin.Text, 99999);
            itemOption.QualityMax = StrToDouble(tbQualityMax.Text, 99999);
            itemOption.LvMin = StrToDouble(tbLvMin.Text, 99999);
            itemOption.LvMax = StrToDouble(tbLvMax.Text, 99999);

            itemOption.PriceMin = tbPriceFilterMin.Text == "" ? 0 : StrToDouble(tbPriceFilterMin.Text, 99999);
            itemOption.RarityAt = (byte)(cbRarity.Items.Count > 1 ? cbRarity.SelectedIndex : 0);

            int total_res_idx = -1;

            for (int i = 0; i < 10; i++)
            {
                Itemfilter itemfilter = new Itemfilter();
                ComboBox comboBox = (ComboBox)this.FindName("cbOpt" + i);

                if (comboBox.SelectedIndex > -1)
                {
                    itemfilter.text = ((TextBox)this.FindName("tbOpt" + i)).Text.Trim();
                    itemfilter.disabled = ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked != true;
                    itemfilter.min = StrToDouble(((TextBox)this.FindName("tbOpt" + i + "_0")).Text, 99999);
                    itemfilter.max = StrToDouble(((TextBox)this.FindName("tbOpt" + i + "_1")).Text, 99999);

                    if (itemfilter.disabled == false && ((CheckBox)this.FindName("tbOpt" + i + "_3")).IsChecked == true)
                    {
                        if (total_res_idx == -1)
                            total_res_idx = itemOption.itemfilters.Count;
                        else
                        {
                            itemOption.itemfilters[total_res_idx].min += itemfilter.min == 99999 ? 0 : itemfilter.min;
                            itemOption.itemfilters[total_res_idx].max += itemfilter.max == 99999 ? 0 : itemfilter.max;
                            continue;
                        }

                        itemfilter.id = "pseudo.pseudo_total_resistance";
                    }
                    else
                    {
                        itemfilter.id = ((FilterEntrie)comboBox.SelectedItem).ID;
                    }

                    itemOption.itemfilters.Add(itemfilter);
                }
            }

            if (ckExact.IsChecked == true) MergeSameStats(itemOption.itemfilters);

            return itemOption;
        }

        private string CreateJson(ItemOption itemOptions, bool useSaleType)
        {
            string BeforeDayToString(int day)
            {
                if (day < 1)
                    return "any";
                else if (day < 3)
                    return "1day";
                else if (day < 7)
                    return "3days";
                else if (day < 14)
                    return "1week";
                return "2weeks";
            }

            try
            {
                JsonData jsonData = new JsonData();
                jsonData.Query = new q_Query();
                q_Query JQ = jsonData.Query;

                jsonData.Sort.Price = "asc";

                if (mItemBaseName == null || mItemBaseName.Ids == null) return "";
                byte lang_type = mItemBaseName.LangType;
                string Inherit = mItemBaseName.Ids.Length > 0 ? mItemBaseName.Ids[0] : "any";

                // 글로벌 서버는 영문 이름/타입으로 검색해야 함
                JQ.Name = RS.ServerLang == 1 ? mItemBaseName.NameEN : mItemBaseName.NameKR;
                JQ.Type = RS.ServerLang == 1 ? mItemBaseName.TypeEN : mItemBaseName.TypeKR;

                JQ.Stats = new q_Stats[1] { new q_Stats { Type = "and", Filters = new q_Stats_filters[0] } };
                JQ.Status.Option = "securable";

                string categoryOption = Inherit == "jewel" ? Inherit : string.Join(".", mItemBaseName.Ids);
                if (itemOptions.ByType && mItemTypeOption != "") categoryOption = mItemTypeOption;
                JQ.Filters.Type.Filters.Category = string.IsNullOrEmpty(categoryOption) ? null : new q_Option { Option = categoryOption };
                JQ.Filters.Type.Filters.Rarity.Option = itemOptions.RarityAt > 0 ? (mParserData.Rarity.Entries[itemOptions.RarityAt - 1].Id) : "any";
                //JQ.Filters.Type.Filters.Rarity.Option = itemOptions.RarityAt > 0 ? RS.lRarity.ElementAt(itemOptions.RarityAt - 1).Key.ToLower() : "any";

                JQ.Filters.Trade.Disabled = mConfigData.Options.SearchBeforeDay == 0;
                JQ.Filters.Trade.Filters.Indexed.Option = BeforeDayToString(mConfigData.Options.SearchBeforeDay);
                JQ.Filters.Trade.Filters.Price.Min = 99999;
                JQ.Filters.Trade.Filters.Price.Max = 99999;

                if (itemOptions.PriceMin > 0)
                {
                    JQ.Filters.Trade.Filters.Price.Min = itemOptions.PriceMin;
                }

                // equipment_filters: 홈(rune_sockets) 체크 또는 DPS(equip.*) 행이 체크됐을 때만 포함
                List<Itemfilter> equipProps = itemOptions.itemfilters.FindAll(f => f.id.StartsWith("equip.") && !f.disabled);
                if (itemOptions.ChkSocket == true || equipProps.Count > 0)
                {
                    JQ.Filters.Equipment = new q_Equipment_filters();
                    if (itemOptions.ChkSocket == true)
                        JQ.Filters.Equipment.Filters.RuneSockets = new q_Min_And_Max { Min = itemOptions.SocketMin, Max = itemOptions.SocketMax };
                    foreach (Itemfilter f in equipProps)
                        JQ.Filters.Equipment.Filters.Set(f.id.Substring(6), new q_Min_And_Max { Min = f.min, Max = f.max });
                }

                // type_filters: 퀄리티 체크시 포함, 미체크시 99999 → 직렬화 후 제거됨
                JQ.Filters.Type.Filters.Quality.Min = itemOptions.ChkQuality == true ? itemOptions.QualityMin : 99999;
                JQ.Filters.Type.Filters.Quality.Max = itemOptions.ChkQuality == true ? itemOptions.QualityMax : 99999;

                // misc_filters: 부패/레벨 체크시에만 포함
                bool useMisc = itemOptions.Corrupt != 0
                    || itemOptions.ChkUnidentify == true
                    || (Inherit != "map" && itemOptions.ChkLv == true);
                if (useMisc)
                {
                    JQ.Filters.Misc = new q_Misc_filters();
                    JQ.Filters.Misc.Filters.Ilvl.Min = itemOptions.ChkLv == true && Inherit != "gem" && Inherit != "map" ? itemOptions.LvMin : 99999;
                    JQ.Filters.Misc.Filters.Ilvl.Max = itemOptions.ChkLv == true && Inherit != "gem" && Inherit != "map" ? itemOptions.LvMax : 99999;
                    JQ.Filters.Misc.Filters.Gem_level.Min = itemOptions.ChkLv == true && Inherit == "gem" ? itemOptions.LvMin : 99999;
                    JQ.Filters.Misc.Filters.Gem_level.Max = itemOptions.ChkLv == true && Inherit == "gem" ? itemOptions.LvMax : 99999;
                    JQ.Filters.Misc.Filters.Corrupted.Option = itemOptions.Corrupt == 1 ? "true" : (itemOptions.Corrupt == 2 ? "false" : "any");
                    JQ.Filters.Misc.Filters.Identified.Option = itemOptions.ChkUnidentify == true ? "false" : "any";
                }

                // map_filters: 맵 티어 체크 또는 경로석 속성(map.*) 행이 체크됐을 때만 포함
                bool useMapTier = Inherit == "map" && itemOptions.ChkLv == true;
                List<Itemfilter> mapProps = itemOptions.itemfilters.FindAll(f => f.id.StartsWith("map.") && !f.disabled);
                if (useMapTier || mapProps.Count > 0)
                {
                    JQ.Filters.Map = new q_Map_filters();
                    if (useMapTier)
                        JQ.Filters.Map.Filters.Tier = new q_Min_And_Max { Min = itemOptions.LvMin, Max = itemOptions.LvMax };
                    foreach (Itemfilter f in mapProps)
                        JQ.Filters.Map.Filters.Set(f.id.Substring(4), new q_Min_And_Max { Min = f.min, Max = f.max });
                }

                // map.* / equip.* 행은 위 map_filters / equipment_filters로 갔으므로 stats에서는 제외
                int statCount = itemOptions.itemfilters.FindAll(f => !f.id.StartsWith("map.") && !f.id.StartsWith("equip.")).Count;

                bool error_filter = false;

                if (statCount > 0)
                {
                    List<q_Stats_filters> andFilters = new List<q_Stats_filters>();
                    List<q_Stats> countGroups = new List<q_Stats>();

                    for (int i = 0; i < itemOptions.itemfilters.Count; i++)
                    {
                        string input = itemOptions.itemfilters[i].text;
                        string id = itemOptions.itemfilters[i].id;
                        string type = itemOptions.itemfilters[i].id.Split('.')[0];
                        if (type == "map" || type == "equip") continue;

                        if (input.Trim() != "")
                        {
                            string type_name = RS.lFilterType[type];

                            DataResult filterResult = Array.Find(mFilterData[lang_type].Result, x => x.Label == type_name);

                            // 무기에 경우 pseudo_adds_[a-z]+_damage 옵션은 공격 시 가 붙음
                            if (type == "pseudo" && Inherit == "weapon" && Regex.IsMatch(id, @"^pseudo.pseudo_adds_[a-z]+_damage$"))
                            {
                                id = id + "_to_attacks";
                            }

                            if (filterResult == null)
                            {
                                continue;
                            }

                            DataEntrie filter = Array.Find(filterResult.Entries, x => x.Id == id && x.Type == type);

                            if (filter != null && (filter.Id ?? "").Trim() != "")
                            {
                                Itemfilter row = itemOptions.itemfilters[i];
                                q_Stats_filters ToStatFilter(string statId) => new q_Stats_filters
                                {
                                    Id = statId,
                                    Disabled = row.disabled,
                                    Value = new q_Min_And_Max { Min = row.min, Max = row.max }
                                };

                                // 문구가 완전히 같은 stat이 여럿이면(예: "주문 피해 #% 증폭" 3개) 텍스트만으로는
                                // 아이템의 실제 ID를 알 수 없다 → "그중 1개 이상 일치"(count) 그룹으로 검색.
                                DataEntrie[] twins = row.disabled ? new DataEntrie[0] : FindSameTextStats(filter, filterResult.Entries);
                                if (twins.Length > 1)
                                {
                                    countGroups.Add(new q_Stats
                                    {
                                        Type = "count",
                                        Value = new q_Min_And_Max { Min = 1, Max = 99999 },
                                        Filters = Array.ConvertAll(twins, t => ToStatFilter(t.Id))
                                    });
                                }
                                else
                                {
                                    andFilters.Add(ToStatFilter(filter.Id));
                                }
                            }
                            else
                            {
                                error_filter = true;
                                itemOptions.itemfilters[i].isNull = true;

                                // 오류 방지를 위해 널값시 아무거나 추가
                                andFilters.Add(new q_Stats_filters
                                {
                                    Id = "temp_ids",
                                    Disabled = true,
                                    Value = new q_Min_And_Max { Min = 99999, Max = 99999 }
                                });
                            }
                        }
                    }

                    countGroups.Insert(0, new q_Stats { Type = "and", Filters = andFilters.ToArray() });
                    JQ.Stats = countGroups.ToArray();
                }

                //if (!ckSocket.Dispatcher.CheckAccess())
                //else if (ckSocket.Dispatcher.CheckAccess())

                string sEntity = Json.Serialize<JsonData>(jsonData);

                if (itemOptions.ByType || JQ.Name == "" || JQ.Filters.Type.Filters.Rarity.Option != "unique")
                {
                    sEntity = sEntity.Replace("\"name\":\"" + JQ.Name + "\",", "");

                    if (Inherit == "jewel" || itemOptions.ByType)
                        sEntity = sEntity.Replace("\"type\":\"" + JQ.Type + "\",", "");
                    else if (Inherit == "prophecy")
                        sEntity = sEntity.Replace("\"type\":\"" + JQ.Type + "\",", "\"name\":\"" + JQ.Type + "\",");
                    else if (JQ.Filters.Type?.Filters?.Category?.Option == "monster.sample")
                        sEntity = sEntity.Replace("\"type\":\"" + JQ.Type + "\",", "\"term\":\"" + JQ.Type + "\",");
                }

                sEntity = sEntity.Replace("{\"max\":99999,\"min\":99999}", "{}").Replace("{\"max\":99999,", "{").Replace(",\"min\":99999}", "}");

                sEntity = sEntity.Replace(",{\"disabled\":true,\"id\":\"temp_ids\",\"value\":{}}", "");
                sEntity = sEntity.Replace("[{\"disabled\":true,\"id\":\"temp_ids\",\"value\":{}}", "[").Replace("[,", "[");

                string tmp = "sale_type|rarity|category|corrupted|synthesised_item|shaper_item|elder_item|crusader_item|redeemer_item|hunter_item|warlord_item|map_shaped|map_elder|map_blighted";
                sEntity = Regex.Replace(sEntity, "\"(" + tmp + ")\":{\"option\":\"any\"},?", "").Replace("},}", "}}");

                // trade_filters 안의 빈 price:{} 제거
                sEntity = sEntity.Replace(",\"price\":{}", "").Replace("\"price\":{},", "");

                if (error_filter)
                {
                    Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background,
                        (ThreadStart)delegate ()
                        {
                            for (int i = 0; i < itemOptions.itemfilters.Count; i++)
                            {
                                if (itemOptions.itemfilters[i].isNull)
                                {
                                    ((TextBox)this.FindName("tbOpt" + i)).Background = System.Windows.Media.Brushes.Red;
                                    ((TextBox)this.FindName("tbOpt" + i + "_0")).Text = "error";
                                    ((TextBox)this.FindName("tbOpt" + i + "_1")).Text = "error";
                                    ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked = false;
                                    ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsEnabled = false;
                                    ((CheckBox)this.FindName("tbOpt" + i + "_3")).Visibility = Visibility.Hidden;
                                }
                            }
                        }
                    );
                }

                return sEntity;
            }
            catch (Exception ex)
            {
                Exception cur = ex;
                while (cur != null)
                {
                    AppLog.Write(string.Format("[CREATEJSON] {0}: {1}\r\n{2}\r\n\r\n", cur.GetType().Name, cur.Message, cur.StackTrace));
                    cur = cur.InnerException;
                }
                return "";
            }
        }

        // 취소는 UI 스레드에서만 일어나므로, UI 스레드에서 취소 여부를 확인한 뒤 갱신하면
        // 취소된 검색이 새 아이템의 화면을 덮어쓸 수 없다.
        private void UpdatePriceUi(System.Threading.CancellationToken ct, Action update)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)delegate ()
            {
                if (!ct.IsCancellationRequested) update();
            });
        }

        private void UpdatePrice(string[] entity, int listCount, System.Threading.CancellationToken ct = default)
        {
            string url_string = "";
            string json_entity = "";
            string msg = "정보가 없습니다";
            string msg_2 = "";

            try
            {
                if (entity.Length > 0 && !string.IsNullOrEmpty(entity[0]))
                {
                    if (entity.Length == 1)
                    {
                        json_entity = entity[0];
                        url_string = RS.TradeApi[RS.ServerLang] + RS.ServerType;

                        // search 보내기 전 강제 throttle: 한도 근접/차단이면 안전해질 때까지 대기.
                        WaitForRateLimit("trade-search-request-limit", ct);
                    }
                    string request_result = entity.Length == 1 ? SendHTTP(json_entity, url_string, mConfigData.Options.ServerTimeout) : null;
                    ct.ThrowIfCancellationRequested();

                    // ninja 화폐 시세 조회 (entity.Length > 1 = 화폐 교환 모드)
                    if (entity.Length > 1)
                    {
                        // 캐시가 없거나 오래됐거나 리그가 바뀌었으면 갱신 (유효하면 바로 돌아옴)
                        FetchNinjaPrices();

                        double haveVal = GetNinjaDivineValue(entity[0]);
                        double wantVal = GetNinjaDivineValue(entity[1]);

                        ParserDictionary haveItem = GetExchangeItem(entity[0]);
                        ParserDictionary wantItem = GetExchangeItem(entity[1]);
                        string haveName = haveItem != null ? haveItem.Text[0] : entity[0];
                        string wantName = wantItem != null ? wantItem.Text[0] : entity[1];
                        haveName = ShortenCurrencyName(haveName);

                        if (haveVal > 0 && wantVal > 0)
                        {
                            double ratio = haveVal / wantVal;
                            string ratioStr = ratio >= 1
                                ? Math.Round(ratio, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)
                                : Math.Round(ratio, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
                            double haveEx = haveVal * mNinjaExaltedRate;
                            string exRounded = (haveEx >= 1 ? Math.Round(haveEx, 1) : Math.Round(haveEx, 2)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                            if (haveVal >= 1)
                            {
                                // 신성 이상: 엑잘 + 신성 표시
                                string divRounded = Math.Round(haveVal, 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
                                msg = "1 " + haveName + " ≈ " + exRounded + " 엑잘 = " + divRounded + " 신성";
                            }
                            else
                            {
                                // 신성 미만: 엑잘만 표시
                                msg = "1 " + haveName + " ≈ " + exRounded + " 엑잘";
                            }
                        }
                        else if (haveVal <= 0)
                        {
                            msg = haveName + " 시세 정보 없음";
                        }

                        UpdatePriceUi(ct, delegate ()
                        {
                            cbPriceListTotal.Text = "";
                        });
                    }
                    else if (request_result == null)
                    {
                        double remain;
                        if (RateLimit.IsBlocked(out remain))
                        {
                            msg = string.Format("너무 잦은 검색으로 일시 제한 — {0}초 후 가능", (int)Math.Ceiling(remain));
                        }
                        else
                        {
                            msg = "거래소 접속이 원활하지 않습니다";
                        }
                    }
                    else if (request_result != null)
                    {
                        int total = 0;
                        int resultCount = 0;
                        Dictionary<string, int> currencys = new Dictionary<string, int>();
                        // 일반 trade API
                        {
                            ResultData resultData = Json.Deserialize<ResultData>(request_result);
                            resultCount = resultData.Result != null ? resultData.Result.Length : 0;

                            if (resultCount > 0)
                            {
                                for (int x = 0; x < listCount; x++)
                                {
                                    string[] tmp = new string[10];
                                    int cnt = x * 10;
                                    if (cnt >= resultData.Result.Length) break;
                                    int tmpLen = 0;
                                    for (int i = 0; i < 10; i++)
                                    {
                                        if (i + cnt >= resultData.Result.Length) break;
                                        // listing id를 URL 경로에 넣기 전 검증 (URL 조작 방지). 비정상 id는 제외.
                                        string lid = resultData.Result[i + cnt];
                                        if (IsSafeTradeId(lid))
                                            tmp[tmpLen++] = lid;
                                    }
                                    if (tmpLen == 0) continue; // 유효한 listing id 없음

                                    string json_result = "";
                                    // 검색 id가 비정상이면 query 생략 (EscapeDataString이 인코딩하지만 방어적으로 검증)
                                    string queryPart = IsSafeTradeId(resultData.ID) ? "?query=" + Uri.EscapeDataString(resultData.ID) : "";
                                    string url = RS.FetchApi[RS.ServerLang] + string.Join(",", tmp, 0, tmpLen) + queryPart;

                                    // fetch 보내기 전 강제 throttle: 거래소가 알려준 한도/차단에 맞춰 대기.
                                    WaitForRateLimit("trade-fetch-request-limit", ct);

                                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(new Uri(url));
                                    request.CookieContainer = new CookieContainer();
                                    request.UserAgent = RS.UserAgent;
                                    request.Timeout = mConfigData.Options.ServerTimeout * 1000;

                                    try
                                    {
                                        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                                        using (StreamReader streamReader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                                        {
                                            CaptureRateLimit(response);
                                            json_result = streamReader.ReadToEnd();
                                        }
                                    }
                                    catch (WebException wex)
                                    {
                                        // 429 등: 헤더로 차단시각 반영 후 이 페이지는 건너뛴다.
                                        // using으로 응답을 닫아 연결 풀 고갈 방지.
                                        using (HttpWebResponse resp = wex.Response as HttpWebResponse)
                                        {
                                            if (resp != null) CaptureRateLimit(resp);
                                        }
                                        json_result = "";
                                    }

                                    if (json_result != "")
                                    {
                                        FetchData fetchData = Json.Deserialize<FetchData>(json_result);
                                        for (int i = 0; i < fetchData.Result.Length; i++)
                                        {
                                            if (fetchData.Result[i] == null) break;
                                            if (fetchData.Result[i].Listing.Price != null && fetchData.Result[i].Listing.Price.Amount > 0)
                                            {
                                                string key = "";
                                                string indexed = fetchData.Result[i].Listing.Indexed;
                                                string account = fetchData.Result[i].Listing.Account.Name;
                                                string currency = fetchData.Result[i].Listing.Price.Currency;
                                                double amount = fetchData.Result[i].Listing.Price.Amount;

                                                ParserDictionary currencyItem = GetExchangeItem(currency);
                                                string keyName = ShortenCurrencyName(currencyItem != null ? currencyItem.Text[0] : currency);

                                                UpdatePriceUi(ct, delegate ()
                                                {
                                                    liPrice.Items.Add(String.Format("{0} {1} [{2}]",
                                                        GetLapsedTime(indexed).PadRight(10, ' '),
                                                        (amount + " " + keyName).PadRight(12, ' '),
                                                        account));
                                                });

                                                // 1 미만을 반올림하면 "0 엑잘"이 되므로 소수점을 그대로 둔다.
                                                double shown = amount < 1 ? Math.Round(amount, 2) : Math.Round(amount - 0.1);
                                                key = (shown > 0 ? shown : amount).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + keyName;
                                                if (currencys.ContainsKey(key)) currencys[key]++;
                                                else currencys.Add(key, 1);
                                                total++;
                                            }
                                        }
                                    }

                                    ct.ThrowIfCancellationRequested();
                                }

                                if (currencys.Count > 0)
                                {
                                    List<KeyValuePair<string, int>> myList = new List<KeyValuePair<string, int>>(currencys);
                                    string first = myList[0].Key;
                                    string last = myList[myList.Count - 1].Key;
                                    myList.Sort((a, b) => -1 * a.Value.CompareTo(b.Value));
                                    for (int i = 0; i < myList.Count; i++)
                                    {
                                        if (i == 2) break;
                                        if (myList[i].Value < 2) continue;
                                        msg_2 += (msg_2 != "" ? ", " : "많은 가격 ") + myList[i].Key + "(" + myList[i].Value + "개)";
                                    }
                                    // 싼 순서로 앞쪽 매물만 조회하므로 last는 전체 최고가가 아니다.
                                    msg = "최저가 " + (first == last ? first : first + " ~ " + last);
                                }
                            }

                            UpdatePriceUi(ct, delegate ()
                            {
                                cbPriceListTotal.Text = total + "/" + resultCount + " 검색";
                            });

                            if (resultData.Total == 0)
                            {
                                msg = "해당 물품의 거래가 없습니다";
                            }
                            else if (currencys.Count == 0)
                            {
                                double remain;
                                if (RateLimit.IsBlocked(out remain))
                                    msg = string.Format("너무 잦은 검색으로 일시 제한 — {0}초 후 가능", (int)Math.Ceiling(remain));
                                else
                                    msg = "시세 조회 실패: 클릭하여 다시 시도해주세요";
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Exception cur = ex;
                while (cur != null)
                {
                    AppLog.Write(string.Format("[UPDATEPRICE] {0}: {1}\r\n{2}\r\n\r\n", cur.GetType().Name, cur.Message, cur.StackTrace));
                    cur = cur.InnerException;
                }
            }
            finally
            {
                UpdatePriceUi(ct, delegate ()
                {
                    mLockUpdatePrice = false; // 취소된 검색이 새 검색의 잠금을 풀지 않도록 여기서 해제
                    if (tkPriceCount.Text == ".") tkPriceCount.Text = ""; // 값 . 이면 읽는중 표시 끝나면 처리
                });

                UpdatePriceUi(ct, delegate ()
                {
                    tkPriceInfo.Text = msg + (msg_2 != "" ? " | " + msg_2 : "");
                });

                UpdatePriceUi(ct, delegate ()
                {
                    if (liPrice.Items.Count == 0)
                    {
                        liPrice.Items.Add(msg + (msg_2 != "" ? " | " + msg_2 : ""));
                    }
                });

                // 시세 표시 완료 → 5초 자동 숨김 타이머 시작/재시작
                UpdatePriceUi(ct, delegate ()
                {
                    RestartHideTimer();
                });
            }
        }

        private Thread priceThread = null;
        private System.Threading.CancellationTokenSource mPriceCts = null;
        private void UpdatePriceThreadWorker(ItemOption itemOptions, string[] exchange)
        {
            if (!mLockUpdatePrice)
            {
                mLockUpdatePrice = true;

                int listCount = (cbPriceListCount.SelectedIndex + 1) * 2;

                liPrice.Items.Clear();
                tkPriceCount.Text = ".";
                tkPriceInfo.Text = "시세 확인중...";
                cbPriceListTotal.Text = "0/0 검색";

                // 이전 토큰 소스 취소 후 해제 (WaitHandle 커널 핸들 누수 방지)
                if (mPriceCts != null)
                {
                    mPriceCts.Cancel();
                    mPriceCts.Dispose();
                }
                mPriceCts = new System.Threading.CancellationTokenSource();
                var token = mPriceCts.Token;

                priceThread = new Thread(() =>
                {
                    try
                    {
                        UpdatePrice(
                            exchange != null ? exchange : new string[1] { CreateJson(itemOptions, true) },
                            listCount,
                            token
                        );

                        if (!token.IsCancellationRequested && mConfigData.Options.AutoSearchDelay > 0 && exchange == null)
                        {
                            // 거래소가 차단 중이면 다음 자동검색을 차단 해제 후로 미룬다(무의미한 대기-검색 반복 방지).
                            double remain;
                            int blockSec = RateLimit.IsBlocked(out remain) ? (int)Math.Ceiling(remain) : 0;
                            int delay = Math.Max(mConfigData.Options.AutoSearchDelay, blockSec);
                            UpdatePriceUi(token, delegate ()
                            {
                                mAutoSearchTimer.Stop();
                                mAutoSearchTimerCount = delay;
                                mAutoSearchTimer.Start();
                            });
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        Exception cur = ex;
                        while (cur != null)
                        {
                            AppLog.Write(string.Format("[THREAD] {0}: {1}\r\n{2}\r\n\r\n", cur.GetType().Name, cur.Message, cur.StackTrace));
                            cur = cur.InnerException;
                        }
                    }
                });
                priceThread.IsBackground = true;
                priceThread.Start();
            }
        }

        // 요청 보내기 전 거래소 rate limit에 맞춰 강제 대기.
        // 백그라운드 검색 스레드에서 호출된다(UI 스레드 아님 → Sleep 허용).
        // 대기 중에는 tkPriceInfo에 남은 초를 표시하고, 취소되면 즉시 중단한다.
        private void WaitForRateLimit(string policy, System.Threading.CancellationToken ct)
        {
            bool waited = false;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                double wait = RateLimit.SecondsToWait(policy);
                if (wait <= 0) break;

                waited = true;
                // 너무 긴 대기는 1초 단위로 쪼개 카운트다운 표시 + 취소 반응.
                int shown = (int)Math.Ceiling(wait);
                string label = RateLimit.BlockedSeconds(policy) > 0
                    ? "너무 잦은 검색으로 일시 제한 — " + shown + "초 후 재개"
                    : "요청 속도 조절 중 — " + shown + "초 대기";
                UpdatePriceUi(ct, delegate ()
                {
                    // 속도 조절/제한 대기 중에는 자동 숨김 타이머를 멈춰 창이 닫히지 않게 한다.
                    // 검색 완료 후 UpdatePrice finally의 RestartHideTimer가 HideDelay로 다시 시작한다.
                    mHideTimer?.Stop();
                    tkPriceInfo.Text = label;
                });

                System.Threading.Thread.Sleep(wait > 1 ? 1000 : (int)(wait * 1000) + 50);
            }

            if (waited)
            {
                UpdatePriceUi(ct, delegate ()
                {
                    tkPriceInfo.Text = "시세 확인중...";
                });
            }
        }

        private int mAutoSearchTimerCount;
        private void AutoSearchTimer_Tick(object sender, EventArgs e)
        {
            // DispatcherTimer.Tick은 이미 UI 스레드 — 추가 BeginInvoke 불필요
            if (mAutoSearchTimerCount < 1)
            {
                mAutoSearchTimer.Stop();
                if (liPrice.Items.Count == 0 && tkPriceCount.Text != ".")
                    tkPriceInfo.Text = (string)tkPriceInfo.Tag;
            }
            else
            {
                mAutoSearchTimerCount--;
                if (liPrice.Items.Count == 0 && tkPriceCount.Text != ".")
                    tkPriceInfo.Text = (string)tkPriceInfo.Tag + " (" + mAutoSearchTimerCount + ")";
            }
        }

        private List<string> ExtractListingBlocks(string json)
        {
            var blocks = new List<string>();
            int search = 0;
            while (true)
            {
                int idx = json.IndexOf("\"listing\"", search);
                if (idx < 0) break;
                int brace = json.IndexOf('{', idx + 9);
                if (brace < 0) break;
                int depth = 0, i = brace;
                bool inStr = false, esc = false;
                while (i < json.Length)
                {
                    char c = json[i];
                    if (esc) { esc = false; }
                    else if (c == '\\' && inStr) { esc = true; }
                    else if (c == '"') { inStr = !inStr; }
                    else if (!inStr)
                    {
                        if (c == '{') depth++;
                        else if (c == '}') { depth--; if (depth == 0) { blocks.Add(json.Substring(brace, i - brace + 1)); search = i + 1; break; } }
                    }
                    i++;
                }
                if (depth != 0) break;
            }
            return blocks;
        }

private ParserDictionary GetExchangeItem(string id)
        {
            ParserDictionary item = Array.Find(mParserData.Currency.Entries, x => x.Id == id);
            if (item == null)
                item = Array.Find(mParserData.Exchange.Entries, x => x.Id == id);

            if (item == null && mStaticData[0]?.Result != null)
            {
                foreach (var group in mStaticData[0].Result)
                {
                    var entry = Array.Find(group.Entries, x => x.Id == id);
                    if (entry != null)
                    {
                        item = new ParserDictionary { Text = new string[] { entry.Text, entry.Text } };
                        break;
                    }
                }
            }

            return item;
        }

        private ParserDictionary GetExchangeItem(int index, string text)
        {
            ParserDictionary item = Array.Find(mParserData.Currency.Entries, x => x.Text[index] == text);
            if (item == null)
                item = Array.Find(mParserData.Exchange.Entries, x => x.Text[index] == text);

            if (item == null && mStaticData[0]?.Result != null)
            {
                foreach (var group in mStaticData[0].Result)
                {
                    var entry = Array.Find(group.Entries, x => x.Text == text);
                    if (entry != null)
                    {
                        item = new ParserDictionary { Id = entry.Id, Text = new string[] { entry.Text, entry.Text } };
                        break;
                    }
                }
            }

            return item;
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (Native.GetForegroundWindow().Equals(Native.FindWindow(RS.PoeClass, RS.PoeCaption)))
            {
                if (!mInstalledHotKey)
                    InstallRegisterHotKey();
            }
            else
            {
                if (mInstalledHotKey)
                    RemoveRegisterHotKey();
            }

            if (!mPausedHotKey)
            {
                TimeSpan diff = DateTime.Now - mMouseHookCallbackTime;
                if (diff.Ticks > 3000000000) // 5분간 콜백 없으면 훅 재등록
                {
                    mMouseHookCallbackTime = DateTime.Now;
                    MouseHook.Start();
                }
            }
        }

        // 마우스 훅 스레드에서 호출된다 → 키 전송은 UI 스레드로 넘겨 훅을 바로 돌려준다.
        private void MouseEvent(object sender, EventArgs e)
        {
            int zDelta = ((MouseHook.MouseEventArgs)e).zDelta;
            if (zDelta == 0) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (mHotkeyProcBlock) return;
                mHotkeyProcBlock = true;
                try { System.Windows.Forms.SendKeys.SendWait(zDelta > 0 ? "{Left}" : "{Right}"); }
                catch { }
                mHotkeyProcBlock = false;
            }));
        }

        // 시세 창이 떠 있는 동안 게임(POE2) 화면 클릭 → 창 자동 숨김.
        // 훅 처리 지연 방지 + 재진입 회피를 위해 Dispatcher로 넘겨 처리.
        private void GameClickEvent(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (this.Visibility == Visibility.Visible)
                {
                    mHideTimer.Stop();
                    this.Visibility = Visibility.Hidden;
                }
            }));
        }

        private static readonly System.Collections.Generic.Dictionary<string, string> sCurrencyShortNames
            = new System.Collections.Generic.Dictionary<string, string>
        {
            { "연금술의 오브", "연금" },
            { "진화의 오브",   "진화" },
            { "바알 오브",     "바알" },
            { "제왕의 오브",   "제왕" },
            { "카오스 오브",   "카오스" },
            { "확장의 오브",   "확장" },
            { "신성한 오브",   "신성" },
            { "엑잘티드 오브", "엑잘" },
        };

        private static string ShortenCurrencyName(string name)
        {
            string result;
            return sCurrencyShortNames.TryGetValue(name, out result) ? result : name;
        }

        // 시세 표시가 끝났을 때 호출 → 자동 숨김 타이머를 처음부터 다시 시작.
        // (새 Ctrl+C 검색마다 호출되어 5초 카운트가 초기화됨)
        private void RestartHideTimer()
        {
            if (mHideTimer == null) return;
            mHideTimer.Stop();
            // HideDelay <= 0 이면 자동 숨김 비활성
            if (mConfigData.Options.HideDelay <= 0) return;
            // 시세 창이 떠 있고, 마우스가 창 위에 없고, 키보드 입력 중(입력 필드 편집)이 아닐 때만 카운트 시작.
            // hover 판정은 실시간 속성 this.IsMouseOver 사용(상태변수 stuck 방지).
            bool canStart = this.Visibility == Visibility.Visible && !this.IsMouseOver && !this.IsKeyboardFocusWithin;
            if (canStart)
                mHideTimer.Start();
        }

        // 설정의 HideDelay 값을 타이머 간격에 반영. 0 이하면 멈춤(자동 숨김 끔).
        private void ApplyHideDelay()
        {
            if (mHideTimer == null) return;
            int sec = mConfigData.Options.HideDelay;
            if (sec <= 0)
            {
                mHideTimer.Stop();
                return;
            }
            mHideTimer.Interval = TimeSpan.FromSeconds(sec);
        }

        private static bool IsAnyDropDownOpen(DependencyObject parent)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is ComboBox combo && combo.IsDropDownOpen) return true;
                if (child is DependencyObject node && IsAnyDropDownOpen(node)) return true;
            }
            return false;
        }

        // 5초 경과 → 시세 창 숨김. 단 마우스가 창 위에 있으면 보류.
        private void HideTimer_Tick(object sender, EventArgs e)
        {
            mHideTimer.Stop();
            // hover/입력 중이면 숨기지 않음 (보류 풀리면 MouseLeave/포커스 변경에서 재시작)
            if (this.IsMouseOver || this.IsKeyboardFocusWithin) return;
            // 드롭다운 목록은 별도 창이라 위 판정에서 빠질 수 있다. 닫힐 때까지 다시 센다.
            if (IsAnyDropDownOpen(this))
            {
                mHideTimer.Start();
                return;
            }
            if (this.Visibility == Visibility.Visible)
                this.Visibility = Visibility.Hidden;
        }

        // "{ENTER}본문{ENTER}" 형식이면 본문만 반환(IME 우회 주입 대상). 본문에 {..} 특수토큰이
        // 더 있거나 형식이 다르면 null → 호출부가 기존 SendKeys로 처리.
        private static string ExtractChatBody(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            const string head = "{ENTER}";
            const string tail = "{ENTER}";
            if (!value.StartsWith(head, StringComparison.OrdinalIgnoreCase)) return null;
            if (!value.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) return null;
            if (value.Length <= head.Length + tail.Length) return null;
            string body = value.Substring(head.Length, value.Length - head.Length - tail.Length);
            if (body.IndexOf('{') >= 0 || body.IndexOf('}') >= 0) return null; // 본문에 특수토큰이 더 있으면 제외
            return body;
        }

        private void InstallRegisterHotKey()
        {
            mInstalledHotKey = true;

            // 0x0: None, 0x1: Alt, 0x2: Ctrl, 0x3: Shift
            for (int i = 0; mConfigData.Shortcuts != null && i < mConfigData.Shortcuts.Length; i++)
            {
                ConfigShortcut shortcut = mConfigData.Shortcuts[i];
                if (shortcut.Keycode > 0 && (shortcut.Value ?? "") != "")
                    Native.RegisterHotKey(mMainHwnd, 10001 + i, (uint)(shortcut.Ctrl ? 0x2 : 0x0), (uint)Math.Abs(shortcut.Keycode));
            }

            // 커스텀 채팅 명령어: 핫키 ID 영역 20001+i 로 분리 등록
            var customCmds = mConfigData.Options?.CustomCommands;
            if (customCmds != null)
            {
                for (int i = 0; i < customCmds.Length; i++)
                {
                    var cc = customCmds[i];
                    if (cc != null && cc.Keycode > 0 && !string.IsNullOrEmpty(cc.Command))
                        Native.RegisterHotKey(mMainHwnd, 20001 + i, 0x0, (uint)Math.Abs(cc.Keycode));
                }
            }
        }

        private void RemoveRegisterHotKey()
        {
            for (int i = 0; mConfigData.Shortcuts != null && i < mConfigData.Shortcuts.Length; i++)
            {
                ConfigShortcut shortcut = mConfigData.Shortcuts[i];
                if (shortcut.Keycode > 0 && (shortcut.Value ?? "") != "")
                    Native.UnregisterHotKey(mMainHwnd, 10001 + i);
            }

            // 커스텀 채팅 명령어 핫키 해제
            var customCmds = mConfigData.Options?.CustomCommands;
            if (customCmds != null)
            {
                for (int i = 0; i < customCmds.Length; i++)
                {
                    var cc = customCmds[i];
                    if (cc != null && cc.Keycode > 0 && !string.IsNullOrEmpty(cc.Command))
                        Native.UnregisterHotKey(mMainHwnd, 20001 + i);
                }
            }

            mInstalledHotKey = false;
        }

        private async void ProcessClipboardAsync()
        {
            if (mIsProcessingClipboard) return;
            mIsProcessingClipboard = true;

            try
            {
                string text = string.Empty;
                // 최대 15번 재시도 (10ms 간격으로 총 150ms 대기)
                for (int i = 0; i < 15; i++)
                {
                    try
                    {
                        if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                        {
                            text = Clipboard.GetText(TextDataFormat.UnicodeText);
                            if (!string.IsNullOrEmpty(text))
                                break;
                        }
                        else if (Clipboard.ContainsText(TextDataFormat.Text))
                        {
                            text = Clipboard.GetText(TextDataFormat.Text);
                            if (!string.IsNullOrEmpty(text))
                                break;
                        }
                    }
                    catch
                    {
                        // 클립보드 락 등으로 실패한 경우 대기
                    }
                    await Task.Delay(10);
                }

                // 15번(150ms) 시도해서 모두 실패했을 때 실행되는 최종 지연 폴백
                if (string.IsNullOrEmpty(text))
                {
                    await Task.Delay(100); // 100ms(0.1초) 추가 지연
                    try
                    {
                        if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                        {
                            text = Clipboard.GetText(TextDataFormat.UnicodeText);
                        }
                        else if (Clipboard.ContainsText(TextDataFormat.Text))
                        {
                            text = Clipboard.GetText(TextDataFormat.Text);
                        }
                    }
                    catch
                    {
                        // 최종 시도 실패는 무시
                    }
                }

                if (!string.IsNullOrEmpty(text))
                {
                    ItemTextParser(text);
                }
            }
            catch (Exception ex)
            {
                Exception cur = ex;
                while (cur != null)
                {
                    AppLog.Write(string.Format("[CLIPBOARD_ASYNC] {0}: {1}\r\n{2}\r\n\r\n", cur.GetType().Name, cur.Message, cur.StackTrace));
                    cur = cur.InnerException;
                }
            }
            finally
            {
                mIsProcessingClipboard = false;
            }
        }

        // {Run} 단축키: 게임에 Ctrl+C를 보내고 클립보드가 채워지기를 기다렸다 검색한다. 기다리는 동안 UI를 막지 않는다.
        private async void CopyAndSearchAsync()
        {
            if (mClipboardBlock) return; // 이미 처리 중
            mClipboardBlock = true;
            try
            {
                System.Windows.Forms.SendKeys.SendWait("^{c}");
                await Task.Delay(300);

                if (Clipboard.ContainsText(TextDataFormat.UnicodeText) || Clipboard.ContainsText(TextDataFormat.Text))
                    ItemTextParser(GetClipText(Clipboard.ContainsText(TextDataFormat.UnicodeText)));
            }
            catch (Exception ex) { AppLog.Write("[HOTKEY] " + ex.Message + "\r\n"); }
            finally { mClipboardBlock = false; }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_SYSCOMMAND && (wParam.ToInt32() & 0xFFF0) == Native.SC_MINIMIZE)
            {
                Hide();
                handled = true;
                return IntPtr.Zero;
            }

            if (msg == Native.WM_CLIPBOARDUPDATE)
            {
                if (!mPausedHotKey && !mClipboardBlock)
                {
                    if (Native.GetForegroundWindow().Equals(Native.FindWindow(RS.PoeClass, RS.PoeCaption)))
                    {
                        ProcessClipboardAsync();
                    }
                }
            }
            else if (!mHotkeyProcBlock && msg == (int)0x312) //WM_HOTKEY
            {
                mHotkeyProcBlock = true;

                IntPtr findHwnd = Native.FindWindow(RS.PoeClass, RS.PoeCaption);

                if (Native.GetForegroundWindow().Equals(findHwnd))
                {
                    int hotkeyId = wParam.ToInt32();
                    if (hotkeyId >= 20001)
                    {
                        int ci = hotkeyId - 20001;
                        var customCmds = mConfigData.Options?.CustomCommands;
                        if (!mPausedHotKey && customCmds != null && ci >= 0 && ci < customCmds.Length)
                        {
                            var cc = customCmds[ci];
                            if (cc != null && cc.Keycode > 0 && !string.IsNullOrEmpty(cc.Command))
                                Native.SendChatCommand(cc.Command);
                        }
                        mHotkeyProcBlock = false;
                        return IntPtr.Zero;
                    }

                    int key_idx = wParam.ToInt32() - 10001;

                    try
                    {
                        ConfigShortcut shortcut = mConfigData.Shortcuts[key_idx];

                        if (shortcut != null && shortcut.Value != null)
                        {
                            string valueLower = shortcut.Value.ToLower();

                            if (valueLower == "{pause}")
                            {
                                mPausedHotKey = !mPausedHotKey;

                                if (mPausedHotKey)
                                {
                                    MessageBox.Show(Application.Current.MainWindow, "프로그램 동작을 일시 중지합니다." + '\n'
                                                    + "다시 시작하려면 일시 중지 단축키를 한번더 누르세요.", "POE 거래소 검색");
                                }
                                else
                                {
                                    MessageBox.Show(Application.Current.MainWindow, "프로그램 동작을 다시 시작합니다.", "POE 거래소 검색");
                                }

                                Native.SetForegroundWindow(findHwnd);
                            }
                            else if (valueLower == "{close}")
                            {
                                if (this.Visibility == Visibility.Hidden)
                                {
                                    Native.SendMessage(findHwnd, 0x0101, new IntPtr(shortcut.Keycode), IntPtr.Zero);
                                }
                                else if (this.Visibility == Visibility.Visible)
                                {
                                    mIsEscHiding = true;
                                    Close();
                                }
                            }
                            else if (!mPausedHotKey)
                            {
                                if (valueLower == "{run}")
                                {
                                    CopyAndSearchAsync();
                                }
                                else
                                {
                                    // 채팅 명령어 전송 (예: {ENTER}/hideout{ENTER}).
                                    // {ENTER}본문{ENTER} 형식이면 본문만 추출해 SendInput 유니코드 주입(IME 우회).
                                    string val = shortcut.Value;
                                    string body = ExtractChatBody(val);
                                    if (body != null)
                                        Native.SendChatCommand(body);
                                    else
                                        System.Windows.Forms.SendKeys.SendWait(val);
                                }
                            }
                        }
                    }
                    catch (Exception)
                    {
                        ForegroundMessage("잘못된 단축키 명령입니다.", "단축키 에러", MessageBoxButton.OK, MessageBoxImage.Error);
                    }

                    handled = true;
                }

                mHotkeyProcBlock = false;
            }

            return IntPtr.Zero;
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
        private static DataEntrie[] FindSameTextStats(DataEntrie entry, DataEntrie[] groupEntries)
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
