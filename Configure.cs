using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace Poe2TradeSearch
{
    internal static class RS
    {
        internal static string PoeClass = "POEWindowClass";
        internal static string PoeCaption = "Path of Exile 2";

        internal static string[] TradeUrl = { "https://poe.kakaogames.com/trade2/search/poe2/", "https://www.pathofexile.com/trade2/search/poe2/" };
        internal static string[] TradeApi = { "https://poe.kakaogames.com/api/trade2/search/poe2/", "https://www.pathofexile.com/api/trade2/search/poe2/" };
        internal static string[] FetchApi = { "https://poe.kakaogames.com/api/trade2/fetch/", "https://www.pathofexile.com/api/trade2/fetch/" };
        internal static string[] ExchangeUrl = { "https://poe.kakaogames.com/trade2/exchange/poe2/", "https://www.pathofexile.com/trade2/exchange/poe2/" };
        internal static string[] ExchangeApi = { "https://poe.kakaogames.com/api/trade2/exchange/poe2/", "https://www.pathofexile.com/api/trade2/exchange/poe2/" };
        internal static string[] LeaguesApi = { "https://poe.kakaogames.com/api/trade2/data/leagues", "https://www.pathofexile.com/api/trade2/data/leagues" };

        internal static string DefaultLeague = "Forbidden Rites";
        internal static List<LeagueEntry> ActiveLeagues = new List<LeagueEntry>();

        internal static string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/136.0.0.0 Safari/537.36";

        internal static byte ServerLang = 0;
        internal static string ServerType = "";

        internal static Dictionary<string, string> lFilterType = new Dictionary<string, string>()
        {
            { "pseudo", "유사"}, { "explicit", "비고정"}, { "implicit", "고정"}, { "fractured", "분열된"},
            { "enchant", "인챈트"},  { "crafted", "제작된"}, { "rune", "증강물"}, { "desecrated", "훼손된"}, { "sanctum", "성역"},
            { "veiled", "장막"}, { "monster", "야수"}, { "delve", "탐광"}, { "skill", "스킬"}
        };
        // 경로석 상단 속성(클립보드 표기 KO/EN) → 거래소 map_filters id.
        // 라벨은 거래소 fetch 응답 item.properties 이름 기준 (2026-10-21 KR/EN 실측). map_gold/map_experience는 매물이 없어 미확인.
        internal static Dictionary<string, string> lWaystoneProperty = new Dictionary<string, string>()
        {
            { "부활 횟수", "map_revives" }, { "Revives Available", "map_revives" },
            { "아이템 희귀도", "map_iir" }, { "Item Rarity", "map_iir" },
            { "무리 규모", "map_packsize" }, { "Pack Size", "map_packsize" },
            { "경로석 출현 확률", "map_bonus" }, { "Waystone Drop Chance", "map_bonus" },
            { "몬스터 효율", "map_magic_monsters" }, { "Monster Effectiveness", "map_magic_monsters" },
            { "몬스터 희귀도", "map_rare_monsters" }, { "Monster Rarity", "map_rare_monsters" }
        };
        // 클립보드 "아이템 종류"(공백 제거) → 거래소 category. "아이템 유형으로 검색"에서 사용.
        // 게임은 "양손 검", 거래소 필터는 "양손검"처럼 띄어쓰기가 달라 공백을 빼고 비교한다.
        internal static Dictionary<string, string> lItemClass = new Dictionary<string, string>()
        {
            { "클로", "weapon.claw" }, { "Claws", "weapon.claw" },
            { "단검", "weapon.dagger" }, { "Daggers", "weapon.dagger" },
            { "한손검", "weapon.onesword" }, { "OneHandSwords", "weapon.onesword" },
            { "한손도끼", "weapon.oneaxe" }, { "OneHandAxes", "weapon.oneaxe" },
            { "한손철퇴", "weapon.onemace" }, { "OneHandMaces", "weapon.onemace" },
            { "창", "weapon.spear" }, { "Spears", "weapon.spear" },
            { "도리깨", "weapon.flail" }, { "Flails", "weapon.flail" },
            { "양손검", "weapon.twosword" }, { "TwoHandSwords", "weapon.twosword" },
            { "양손도끼", "weapon.twoaxe" }, { "TwoHandAxes", "weapon.twoaxe" },
            { "양손철퇴", "weapon.twomace" }, { "TwoHandMaces", "weapon.twomace" },
            { "육척봉", "weapon.warstaff" }, { "Quarterstaves", "weapon.warstaff" },
            { "부적", "weapon.talisman" }, { "Talismans", "weapon.talisman" },
            { "활", "weapon.bow" }, { "Bows", "weapon.bow" },
            { "석궁", "weapon.crossbow" }, { "Crossbows", "weapon.crossbow" },
            { "마법봉", "weapon.wand" }, { "Wands", "weapon.wand" },
            { "셉터", "weapon.sceptre" }, { "Sceptres", "weapon.sceptre" },
            { "지팡이", "weapon.staff" }, { "Staves", "weapon.staff" },
            { "낚싯대", "weapon.rod" }, { "FishingRods", "weapon.rod" },
            { "덫", "weapon.trap" }, { "Traps", "weapon.trap" },
            { "투구", "armour.helmet" }, { "Helmets", "armour.helmet" },
            { "갑옷", "armour.chest" }, { "BodyArmours", "armour.chest" },
            { "장갑", "armour.gloves" }, { "Gloves", "armour.gloves" },
            { "장화", "armour.boots" }, { "Boots", "armour.boots" },
            { "화살통", "armour.quiver" }, { "Quivers", "armour.quiver" },
            { "방패", "armour.shield" }, { "Shields", "armour.shield" },
            { "거대방패", "armour.towershield" }, { "TowerShields", "armour.towershield" },
            { "타지", "armour.targe" }, { "Targes", "armour.targe" },
            { "문양방패", "armour.crestshield" }, { "CrestShields", "armour.crestshield" },
            { "집중구", "armour.focus" }, { "Foci", "armour.focus" },
            { "버클러", "armour.buckler" }, { "Bucklers", "armour.buckler" },
            { "목걸이", "accessory.amulet" }, { "Amulets", "accessory.amulet" },
            { "허리띠", "accessory.belt" }, { "Belts", "accessory.belt" },
            { "반지", "accessory.ring" }, { "Rings", "accessory.ring" }
        };
        internal static Dictionary<string, bool> lDefaultPosition = new Dictionary<string, bool>();

        /// <summary>
        /// 게임 문구는 같은데 서판 종류·희귀도에 따라 거래소 ID가 갈리는 옵션 쌍. 검색할 때 "둘 중 하나"로 묶는다.
        /// 숫자만 다른 옵션을 자동으로 묶으면 안 된다: "추가 균열 1개"와 "추가 균열 3개"는 서로 다른 옵션이다.
        /// </summary>
        internal static readonly Dictionary<string, string> lLinkedStat = new Dictionary<string, string>()
        {
            { "stat_3490187949", "stat_1070816711" }, { "stat_1070816711", "stat_3490187949" }, // 지도에 심연 #개 / 1개 추가 등장
            { "stat_3240183538", "stat_3040603554" }, { "stat_3040603554", "stat_3240183538" }, // 지도에 금고 #개 / 1개 추가 등장
            { "stat_358129101", "stat_775597083" }, { "stat_775597083", "stat_358129101" }      // 지도에 아즈메리 혼백 #개 / 1개 추가 등장
        };

        internal static Dictionary<string, bool> lDisable = new Dictionary<string, bool>()
        {
            { "stat_57434274", true}, { "stat_3666934677", true}
        };

        internal static Dictionary<string, byte> lParticular = new Dictionary<string, byte>()
        {
            { "stat_210067635", 1}, { "stat_691932474", 1}, { "stat_3885634897", 1}, { "stat_2223678961", 1},
            { "stat_1940865751", 1}, { "stat_3336890334", 1}, { "stat_709508406", 1}, { "stat_1037193709", 1}, { "stat_821021828", 1 },
            { "stat_55876295", 1 }, { "stat_1574531783", 1 },
            { "stat_4052037485", 2}, { "stat_4015621042", 2}, { "stat_124859000", 2}, { "stat_53045048", 2},
            { "stat_1062208444", 2}, { "stat_3484657501", 2}, { "stat_3321629045", 2}, { "stat_1999113824", 2}, { "stat_2451402625", 2}, { "stat_3523867985", 2 },
            { "stat_2481353198", 2 }
        };

        internal static Dictionary<string, bool> lResistance = new Dictionary<string, bool>()
        {
            { "stat_4220027924", true }, { "stat_3372524247", true }, { "stat_1671376347", true }, { "stat_2923486259", true },
            { "stat_2915988346", true }, { "stat_4277795662", true }, { "stat_3441501978", true }
        };

        internal static Dictionary<string, string> lPseudo = new Dictionary<string, string>()
        {
            // POE2에 실제로 존재하는 pseudo stat만 등록
            { "stat_4220027924", "pseudo_total_cold_resistance" }, { "stat_3372524247", "pseudo_total_fire_resistance" }, { "stat_1671376347", "pseudo_total_lightning_resistance" }, { "stat_2923486259", "pseudo_total_chaos_resistance" },
            { "stat_3299347043", "pseudo_total_life" }, { "stat_1050105434", "pseudo_total_mana" }, { "stat_3489782002", "pseudo_total_energy_shield" }, { "stat_2482852589", "pseudo_increased_energy_shield" },
            { "stat_4080418644", "pseudo_total_strength" }, { "stat_3261801346", "pseudo_total_dexterity" }, { "stat_328541901", "pseudo_total_intelligence" },
            { "stat_2250533757", "pseudo_increased_movement_speed" }
        };
    }

    /// <summary>
    /// 저장 도중 앱이나 PC가 꺼져도 기존 파일이 깨지지 않도록, 임시 파일에 다 쓴 뒤 교체한다.
    /// </summary>
    internal static class SafeFile
    {
        private static readonly object sLock = new object();

        internal static void WriteAllText(string path, string text)
        {
            lock (sLock)
            {
                string tempPath = path + ".tmp";
                byte[] bom = System.Text.Encoding.UTF8.GetPreamble();
                byte[] body = System.Text.Encoding.UTF8.GetBytes(text);
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                {
                    fs.Write(bom, 0, bom.Length);
                    fs.Write(body, 0, body.Length);
                    fs.Flush(true); // 교체 전에 디스크까지 기록
                }

                if (File.Exists(path)) File.Replace(tempPath, path, null);
                else File.Move(tempPath, path);
            }
        }
    }

    public partial class WinMain : Window
    {
        private ConfigData mConfigData;
        private ParserData mParserData;
        private ItemBaseName mItemBaseName;

        private PoeData[] mFilterData = new PoeData[2];
        private PoeData[] mItemsData = new PoeData[2];
        private PoeData[] mStaticData = new PoeData[2];

        // 파싱 성능: 필터 엔트리를 "숫자→# 정규화 + 끝 (접미) 제거" 키로 미리 색인.
        // Ctrl+C 파싱 때 mFilterData[z].Result 전체 선형스캔 대신 이 딕셔너리로 후보만 뽑고,
        // 기존 rgx.IsMatch 검증은 그대로 후보에 적용 → 결과 동일, 속도만 개선. (docs/ctrlc-freeze-parsing-perf.md B안)
        private System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FilterIndexEntry>>[] mFilterIndex
            = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FilterIndexEntry>>[2];

        internal sealed class FilterIndexEntry
        {
            internal DataResult Result;
            internal DataEntrie Entrie;
        }

        private bool mDisableClip = false;
        private bool mAdministrator = false;

        // 시세 표시 후 일정 시간 뒤 시세 창 자동 숨김용
        // (hover 보류는 상태변수 대신 WinMain의 실시간 this.IsMouseOver로 판정 — stuck 방지)
        private System.Windows.Threading.DispatcherTimer mHideTimer;

        private static int closeKeyCode = 0;

        private void SaveConfig()
        {
#if DEBUG
            string configPath = System.IO.Path.GetFullPath(@"..\..\") + "_POE_Data\\";
#else
            // 사용자 설정은 %APPDATA%\Poe2TradeSearch\ 에 저장 (Setting()과 동일 경로).
            string configPath = System.IO.Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                "Poe2TradeSearch") + "\\";
            System.IO.Directory.CreateDirectory(configPath);
#endif
            try
            {
                string json = Json.Serialize<ConfigData>(mConfigData);
                SafeFile.WriteAllText(configPath + "Config.txt", json);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Application.Current.MainWindow, ex.Message, "설정 저장 실패");
            }
        }

        // 설정 파일이 깨졌으면 원본을 Config.bad.txt로 남기고 기본 설정으로 시작한다 (예전엔 켤 때마다 종료됐다).
        private ConfigData DeserializeConfig(string json, string configPath)
        {
            try
            {
                ConfigData config = Json.Deserialize<ConfigData>(json);
                if (config != null) return config;
            }
            catch (Exception ex) { AppLog.Write("[CONFIG] " + ex.Message + "\r\n"); }

            try { SafeFile.WriteAllText(configPath + "Config.bad.txt", json); }
            catch (Exception ex) { AppLog.Write("[CONFIG] 백업 실패: " + ex.Message + "\r\n"); }

            MessageBox.Show(Application.Current.MainWindow,
                "설정 파일이 손상되어 기본 설정으로 시작합니다.\n기존 파일은 Config.bad.txt로 보관했습니다.\n\n" + configPath, "설정 복구");
            return ConfigData.CreateDefault();
        }

        private bool Setting()
        {
#if DEBUG
            string path = System.IO.Path.GetFullPath(@"..\..\") + "_POE_Data\\";
            string configPath = path; // Debug에서는 동일 경로 사용
#else
            // 동봉 데이터(Parser/Filters 등)는 exe 옆 data\ 에서 읽는다.
            string path = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) + "\\data\\";
            // 사용자 설정(Config.txt)은 앱 위치와 무관한 %APPDATA%\Poe2TradeSearch\ 에 둔다.
            string configPath = System.IO.Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                "Poe2TradeSearch") + "\\";
            System.IO.Directory.CreateDirectory(configPath);
#endif
            FileStream fs = null;
            try
            {
                if (!File.Exists(configPath + "Config.txt"))
                {
                    // 기존 사용자 마이그레이션: exe 옆 data\Config.txt 가 있으면 AppData로 복사.
                    if (configPath != path && File.Exists(path + "Config.txt"))
                    {
                        File.Copy(path + "Config.txt", configPath + "Config.txt", false);
                    }
                }

                if (!File.Exists(configPath + "Config.txt"))
                {
                    // 최초 실행: 완전한 기본 설정을 만들어 저장한다.
                    mConfigData = ConfigData.CreateDefault();
                    SaveConfig();
                }
                else
                {
                    fs = new FileStream(configPath + "Config.txt", FileMode.Open);
                    using (StreamReader reader = new StreamReader(fs))
                    {
                        fs = null;
                        string json = reader.ReadToEnd();
                        mConfigData = DeserializeConfig(json, configPath);
                    }
                }

                // 역직렬화 결과 방어: 핵심 멤버가 비어 있으면 기본값으로 보정.
                if (mConfigData == null) mConfigData = ConfigData.CreateDefault();
                if (mConfigData.Options == null) mConfigData.Options = ConfigData.CreateDefault().Options;
                if (mConfigData.Shortcuts == null) mConfigData.Shortcuts = ConfigData.CreateDefault().Shortcuts;
                if (mConfigData.Options.CustomCommands == null) mConfigData.Options.CustomCommands = ConfigData.CreateDefault().Options.CustomCommands;
                if (string.IsNullOrEmpty(mConfigData.Options.League)) mConfigData.Options.League = RS.DefaultLeague;

                if (mConfigData.Options.SearchPriceCount > 80)
                    mConfigData.Options.SearchPriceCount = 80;

                // 업데이트 오류시 Parser.txt가 지워질수 있어 존재여부 체크
                if (File.Exists(path + "Parser.txt"))
                {
                    fs = new FileStream(path + "Parser.txt", FileMode.Open);
                    using (StreamReader reader = new StreamReader(fs))
                    {
                        fs = null;
                        string json = reader.ReadToEnd();
                        mParserData = Json.Deserialize<ParserData>(json);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Application.Current.MainWindow, ex.Message, "에러");
                return false;
            }
            finally
            {
                if (fs != null)
                    fs.Dispose();
            }

            return true;
        }

        private bool LoadData(out string outString)
        {
#if DEBUG
            string path = System.IO.Path.GetFullPath(@"..\..\") + "_POE_Data\\";
#else
            string path = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) + "\\data\\";
#endif
            outString = "";
            try
            {
                mFilterData = LoadDataPair(path, "Filters", FilterDataUpdate);
                mItemsData = LoadDataPair(path, "Items", ItemDataUpdate);
                mStaticData = LoadDataPair(path, "Static", StaticDataUpdate);
                BuildFilterIndex(0);
                BuildFilterIndex(1);
            }
            catch (Exception ex)
            {
                outString = ex.Message;
                AppLog.Write("[LOADDATA] " + ex + "\r\n");
                MessageBox.Show(Application.Current.MainWindow, ex.Message, "에러");
                return false;
            }
            return true;
        }

        // 파일이 없거나 깨져 있으면 거래소에서 새로 받아 읽는다.
        private PoeData[] LoadDataPair(string path, string prefix, Func<string, bool> download)
        {
            PoeData[] data = TryReadDataPair(path, prefix);
            if (data == null && download(path)) data = TryReadDataPair(path, prefix);
            if (data == null)
                throw new InvalidDataException("거래소 데이터(" + prefix + ")를 준비하지 못했습니다.\n네트워크 연결과 data 폴더의 쓰기 권한을 확인해주세요.");
            return data;
        }

        private PoeData[] TryReadDataPair(string path, string prefix)
        {
            if (!File.Exists(path + prefix + "KO.txt") || !File.Exists(path + prefix + "EN.txt")) return null;
            try
            {
                PoeData[] data = ReadDataPair(path, prefix);
                return Array.TrueForAll(data, x => x?.Result != null && x.Result.Length > 0) ? data : null;
            }
            catch (Exception ex)
            {
                AppLog.Write("[LOADDATA] " + prefix + " 읽기 실패: " + ex.Message + "\r\n");
                return null;
            }
        }

        // 숫자(정수/소수)를 부호까지 #로 치환. 거래소 문구의 "+#"도 #로 맞춘다:
        // 게임 문구 "+38%"는 "#%"가 되므로, 그대로 두면 "+#%"로 색인된 옵션을 찾지 못한다.
        private static readonly Regex sNumToHash = new Regex(@"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+|[+-]#", RegexOptions.Compiled);
        // 문자열 끝의 (접미) 1개 제거. rgx가 끝 (…)를 선택 허용하므로 색인 키에서 벗겨 후보를 넓게 잡는다.
        private static readonly Regex sTrailParen = new Regex(@"\([^()]+\)$", RegexOptions.Compiled);
        // input 정규화와 동일: (en)태그, (범위), 빈/텍스트괄호 제거. (Methods.cs 매칭부와 반드시 일치시킬 것)
        private static readonly Regex sEnTag = new Regex(@" \([a-zA-Z]+\)", RegexOptions.Compiled);
        private static readonly Regex sRangeParen = new Regex(@"\([+-]?[0-9]+\.?[0-9]*-[+-]?[0-9]+\.?[0-9]*\)", RegexOptions.Compiled);
        private static readonly Regex sTextParen = new Regex(@"\([^()0-9]*\)", RegexOptions.Compiled);

        // 색인/조회 공통 키. Methods.cs의 input 정규화 파이프라인과 동일하게 맞춰야 후보 누락이 없다:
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

        // FiltersKO/EN 로드 직후 1회 호출. 엔트리를 정규화 키로 색인한다.
        // 한 엔트리는 (원문 텍스트 키)와 (숫자→# 키) 양쪽에 등록 — 기존 Array.FindAll이 두 형태 모두 매칭했기 때문.
        private void BuildFilterIndex(int z)
        {
            var index = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FilterIndexEntry>>();
            if (mFilterData[z]?.Result != null)
            {
                foreach (DataResult dr in mFilterData[z].Result)
                {
                    if (dr.Entries == null) continue;
                    foreach (DataEntrie e in dr.Entries)
                    {
                        var item = new FilterIndexEntry { Result = dr, Entrie = e };
                        AddToFilterIndex(index, FilterIndexKey(e.Text), item);
                    }
                }
            }
            mFilterIndex[z] = index;
        }

        private static void AddToFilterIndex(
            System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<FilterIndexEntry>> index,
            string key, FilterIndexEntry item)
        {
            if (!index.TryGetValue(key, out var list))
            {
                list = new System.Collections.Generic.List<FilterIndexEntry>();
                index[key] = list;
            }
            // 같은 (Result,Entrie) 중복 등록 방지
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i].Entrie, item.Entrie) && ReferenceEquals(list[i].Result, item.Result)) return;
            list.Add(item);
        }
    }
}