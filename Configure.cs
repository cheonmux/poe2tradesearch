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
        internal static Dictionary<string, bool> lDefaultPosition = new Dictionary<string, bool>();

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
                System.IO.File.WriteAllText(configPath + "Config.txt", json, System.Text.Encoding.UTF8);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Application.Current.MainWindow, ex.Message, "설정 저장 실패");
            }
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
                        mConfigData = Json.Deserialize<ConfigData>(json);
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
            FileStream fs = null;
            string s = "";
            try
            {
                string[] required = { "FiltersKO", "FiltersEN", "ItemsKO", "ItemsEN", "StaticKO", "StaticEN" };
                bool needDownload = false;
                foreach (string item in required)
                    if (!File.Exists(path + item + ".txt")) { needDownload = true; break; }

                if (needDownload)
                {
                    if (!FilterDataUpdate(path) || !ItemDataUpdate(path) || !StaticDataUpdate(path))
                    {
                        s = "생성 실패";
                        throw new UnauthorizedAccessException("failed to create database");
                    }
                }

                s = "FiltersKO.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mFilterData[0] = Json.Deserialize<PoeData>(json);
                    BuildFilterIndex(0);
                }

                s = "FiltersEN.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mFilterData[1] = Json.Deserialize<PoeData>(json);
                    BuildFilterIndex(1);
                }

                s = "ItemsKO.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mItemsData[0] = Json.Deserialize<PoeData>(json);
                }

                s = "ItemsEN.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mItemsData[1] = Json.Deserialize<PoeData>(json);
                }

                s = "StaticKO.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mStaticData[0] = Json.Deserialize<PoeData>(json);
                }

                s = "StaticEN.txt";
                fs = new FileStream(path + s, FileMode.Open);
                using (StreamReader reader = new StreamReader(fs))
                {
                    fs = null;
                    string json = reader.ReadToEnd();
                    mStaticData[1] = Json.Deserialize<PoeData>(json);
                }
            }
            catch (Exception ex)
            {
                outString = s;
                MessageBox.Show(Application.Current.MainWindow, ex.Message, "에러");
                return false;
            }
            finally
            {
                if (fs != null) fs.Dispose();
            }

            outString = s;
            return true;
        }

        // 숫자(정수/소수)를 #로 치환. 매칭 로직 곳곳에서 쓰는 것과 동일한 패턴.
        private static readonly Regex sNumToHash = new Regex(@"[+-]?[0-9]+\.[0-9]+|[+-]?[0-9]+", RegexOptions.Compiled);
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