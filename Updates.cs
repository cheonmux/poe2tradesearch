// 0.5.22 (2026-12-30): 거래소 옵션 목록 자동 갱신 수정
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;

namespace Poe2TradeSearch
{
    public partial class WinMain : Window
    {

        private string SendHTTPWithRetry(string entity, string urlString, int timeout = 5, int maxRetries = 3, int delayMs = 1000)
        {
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                string result = SendHTTP(entity, urlString, timeout);
                if (!string.IsNullOrEmpty(result))
                {
                    return result;
                }

                if (attempt < maxRetries)
                {
                    Thread.Sleep(delayMs);
                }
            }
            return null;
        }

        private void ProcessFilterData(PoeData rootClass, bool isKR)
        {
            for (int i = 0; i < rootClass.Result.Length; i++)
            {
                // 빈 그룹이 오면 아래 Entries[0]에서 터져 자동 갱신이 매번 실패한다.
                if (rootClass.Result[i].Entries == null || rootClass.Result[i].Entries.Length == 0) continue;

                if (
                    rootClass.Result[i].Entries.Length > 0
                    && RS.lFilterType.ContainsKey(rootClass.Result[i].Entries[0].Type)
                )
                {
                    rootClass.Result[i].Label = RS.lFilterType[rootClass.Result[i].Entries[0].Type];
                }

                if (rootClass.Result[i].Entries[0].Type == "monster")
                {
                    for (int j = 0; j < rootClass.Result[i].Entries.Length; j++)
                    {
                        rootClass.Result[i].Entries[j].Text = rootClass.Result[i].Entries[j].Text.Replace(" (×#)", "");
                    }
                }
            }

            string local = isKR ? "(특정)" : " (Local)";

            foreach (KeyValuePair<string, byte> itm in RS.lParticular)
            {
                for (int i = 0; i < rootClass.Result.Length; i++)
                {
                    int index = Array.FindIndex(rootClass.Result[i].Entries, x => x.Id.Substring(x.Id.IndexOf(".") + 1) == itm.Key);
                    if (index > -1)
                    {
                        rootClass.Result[i].Entries[index].Text = rootClass.Result[i].Entries[index].Text.Replace(local, "");
                        rootClass.Result[i].Entries[index].Part = itm.Value == 1 ? "weapon" : "armour";
                    }
                }
            }

            foreach (KeyValuePair<string, bool> itm in RS.lDisable)
            {
                for (int i = 0; i < rootClass.Result.Length; i++)
                {
                    int index = Array.FindIndex(rootClass.Result[i].Entries, x => x.Id.Substring(x.Id.IndexOf(".") + 1) == itm.Key);
                    if (index > -1)
                    {
                        rootClass.Result[i].Entries[index].Text = "__DISABLE__";
                        rootClass.Result[i].Entries[index].Part = "Disable";
                    }
                }
            }
        }

        private bool FilterDataUpdate(string path)
        {
            return DataPairUpdate(path, "stats", "Filters", ProcessFilterData);
        }

        private bool ItemDataUpdate(string path)
        {
            return DataPairUpdate(path, "items", "Items", null);
        }

        private bool StaticDataUpdate(string path)
        {
            return DataPairUpdate(path, "static", "Static", null);
        }

        // 거래소 data/{api}를 KR/EN 받아 {prefix}KO.txt / {prefix}EN.txt로 저장.
        // 둘 다 받고 파싱까지 성공한 뒤에만 쓴다 (한쪽만 덮어써지는 것 방지).
        // 예외는 여기서 막는다: 스레드에서 새면 앱이 종료된다 (응답이 오류 페이지인 경우 등).
        private bool DataPairUpdate(string path, string api, string prefix, Action<PoeData, bool> process)
        {
            bool success = false;
            string krUrl = "https://poe.kakaogames.com/api/trade2/data/" + api;
            string enUrl = "https://www.pathofexile.com/api/trade2/data/" + api;

            Thread thread = new Thread(() =>
            {
                try
                {
                    string krResult = SendHTTPWithRetry(null, krUrl, 5, 3, 1000);
                    if (string.IsNullOrEmpty(krResult)) return;

                    string enResult = SendHTTPWithRetry(null, enUrl, 5, 3, 1000);
                    if (string.IsNullOrEmpty(enResult)) return;

                    PoeData krData = Json.Deserialize<PoeData>(krResult);
                    PoeData enData = Json.Deserialize<PoeData>(enResult);
                    if (krData?.Result == null || enData?.Result == null) return;

                    process?.Invoke(krData, true);
                    process?.Invoke(enData, false);

                    string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                    krData.Upddate = now;
                    enData.Upddate = now;
                    string krJson = Json.Serialize<PoeData>(krData);
                    string enJson = Json.Serialize<PoeData>(enData);

                    SafeFile.WriteAllText(path + prefix + "KO.txt", krJson);
                    SafeFile.WriteAllText(path + prefix + "EN.txt", enJson);

                    success = true;
                }
                catch (Exception ex) { AppLog.Write("[REFRESH] " + prefix + " 데이터 받기 실패: " + ex.Message + "\r\n"); }
            });

            thread.Start();
            thread.Join();

            return success;
        }

        // 거래소 데이터(Filters/Items/Static)가 이 시간보다 오래됐으면 다시 받는다.
        private const double DataRefreshHours = 24;

        // 갱신이 겹치지 않게 막는다. UI 스레드에서만 읽고 쓴다.
        private bool mDataRefreshing = false;

        // 앱 시작 시와 1시간마다 호출. 패치로 추가된 mod/베이스가 옛 목록 때문에 매칭되지 않는 시간을 줄인다.
        // 백그라운드에서 받고, 성공한 데이터만 메모리에 교체한다. 실패하면 기존 파일을 그대로 쓰고 다음 시간에 다시 시도한다.
        private void RefreshDataIfStale()
        {
#if DEBUG
            string path = System.IO.Path.GetFullPath(@"..\..\") + "_POE_Data\\";
#else
            string path = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) + "\\data\\";
#endif
            if (mDataRefreshing) return;
            if (!IsDataStale(path, "Filters") && !IsDataStale(path, "Items") && !IsDataStale(path, "Static")) return;

            mDataRefreshing = true;
            ShowDataState("거래소 데이터 갱신 중…", "최신 옵션 목록을 받고 있습니다. 끝나기 전에는 새로 추가된 옵션이 인식되지 않을 수 있습니다.");

            System.Threading.Tasks.Task.Run(() =>
            {
                // 하나가 실패해도 나머지는 받는다. 옵션 목록(Filters)이 가장 중요하므로 먼저 받아 바로 적용한다.
                bool filters = RefreshPair(path, "Filters", FilterDataUpdate, data =>
                {
                    mFilterData = data;
                    BuildFilterIndex(0);
                    BuildFilterIndex(1);
                });
                bool items = RefreshPair(path, "Items", ItemDataUpdate, data => mItemsData = data);
                bool statics = RefreshPair(path, "Static", StaticDataUpdate, data => mStaticData = data);

                Dispatcher.BeginInvoke((Action)(() =>
                {
                    mDataRefreshing = false;
                    if (filters && items && statics) ShowDataState("", null);
                    else ShowDataState("⚠ 거래소 데이터 갱신 실패", "이전에 받은 목록을 사용합니다. 새로 추가된 옵션이 인식되지 않을 수 있습니다.\n1시간 안에 자동으로 다시 시도하며, 앱을 다시 켜면 바로 시도합니다.");
                }));
            });
        }

        // 파일 수정 시각 기준: 기존 파일엔 upddate가 없는 경우가 있어 신뢰할 수 없다.
        private static bool IsDataStale(string path, string prefix)
        {
            return Array.Exists(new[] { "KO.txt", "EN.txt" }, x =>
                !File.Exists(path + prefix + x)
                || (DateTime.UtcNow - File.GetLastWriteTimeUtc(path + prefix + x)).TotalHours >= DataRefreshHours);
        }

        // 오래된 데이터만 받아 교체한다. 받을 필요가 없었거나 성공하면 true.
        private bool RefreshPair(string path, string prefix, Func<string, bool> download, Action<PoeData[]> apply)
        {
            try
            {
                if (!IsDataStale(path, prefix)) return true;
                if (!download(path)) return false;

                PoeData[] data = ReadDataPair(path, prefix);
                // 파싱(UI 스레드)과 겹치지 않게 교체는 UI 스레드에서.
                Dispatcher.BeginInvoke((Action)(() => apply(data)));
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("[REFRESH] " + prefix + " 갱신 실패: " + ex.Message + "\r\n");
                return false;
            }
        }

        private void ShowDataState(string text, string toolTip)
        {
            tbDataState.Text = text;
            tbDataState.ToolTip = toolTip;
        }

        // {prefix}KO.txt, {prefix}EN.txt → [0]=KO, [1]=EN
        private PoeData[] ReadDataPair(string path, string prefix)
        {
            return new PoeData[]
            {
                Json.Deserialize<PoeData>(File.ReadAllText(path + prefix + "KO.txt", Encoding.UTF8)),
                Json.Deserialize<PoeData>(File.ReadAllText(path + prefix + "EN.txt", Encoding.UTF8))
            };
        }

        // 시작 시 GitHub 최신 릴리스와 현재 버전을 비교해 새 버전이 있으면 알림.
        // 네트워크 오류 등은 조용히 무시 (업데이트 확인 실패가 앱 사용을 막지 않도록).
        private const string ReleaseLatestApi = "https://api.github.com/repos/cheonmux/poe2tradesearch/releases/latest";
        private string mLatestUpdateUrl = null;

        private void CheckUpdate(bool manualClick = false)
        {
            // 마우스 훅 딜레이 회피 위해 다른 데이터 갱신과 동일하게 쓰레드 처리.
            Thread thread = new Thread(() =>
            {
                try
                {
                    string sResult = SendHTTP(null, ReleaseLatestApi, 5);
                    if (string.IsNullOrEmpty(sResult))
                    {
                        if (manualClick)
                        {
                            Dispatcher.BeginInvoke((Action)delegate ()
                            {
                                MessageBox.Show(
                                    Application.Current.MainWindow,
                                    "업데이트 정보를 가져올 수 없습니다.\n네트워크 연결을 확인해주세요.",
                                    "업데이트 확인",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                            });
                        }
                        return;
                    }

                    GithubRelease release = Json.Deserialize<GithubRelease>(sResult);
                    if (release == null || release.Prerelease || string.IsNullOrEmpty(release.TagName))
                    {
                        if (manualClick)
                        {
                            Dispatcher.BeginInvoke((Action)delegate ()
                            {
                                MessageBox.Show(
                                    Application.Current.MainWindow,
                                    "최신 버전을 사용 중입니다.",
                                    "업데이트 확인",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                            });
                        }
                        return;
                    }

                    if (!TryParseVersion(release.TagName, out Version latest)) return;
                    if (!TryParseVersion(GetFileVersion(), out Version current)) return;

                    if (latest <= current)
                    {
                        if (manualClick)
                        {
                            Dispatcher.BeginInvoke((Action)delegate ()
                            {
                                MessageBox.Show(
                                    Application.Current.MainWindow,
                                    "최신 버전을 사용 중입니다.",
                                    "업데이트 확인",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                            });
                        }
                        return;
                    }

                    string url = string.IsNullOrEmpty(release.HtmlUrl)
                        ? "https://github.com/cheonmux/poe2tradesearch/releases/latest"
                        : release.HtmlUrl;

                    Dispatcher.BeginInvoke((Action)delegate ()
                    {
                        mLatestUpdateUrl = url;
                        // 구버전인 경우 눈에 확 띄는 문구와 굵은 글씨로 변경
                        tbVersion.Text = "🔔 새 버전(v" + latest.ToString(3) + ") 업데이트 가능! [클릭하여 다운로드]";
                        tbVersion.Foreground = System.Windows.Media.Brushes.OrangeRed;
                        tbVersion.FontWeight = FontWeights.Bold;
                        tbVersion.ToolTip = "클릭하면 최신 버전 다운로드 페이지가 열립니다.\n(현재: v" + current.ToString(3) + " → 최신: v" + latest.ToString(3) + ")";

                        // 수동 클릭 시 혹은 업데이트 팝업을 직접 요청했을 때만 MessageBox 노출
                        if (manualClick)
                        {
                            MessageBoxResult r = MessageBox.Show(
                                Application.Current.MainWindow,
                                "새 버전이 있습니다!\n\n현재: v" + current.ToString(3) + "\n최신: " + release.TagName + "\n\n최신 리그 호환성 및 버그 수정을 위해 업데이트를 권장합니다.\n다운로드 페이지를 여시겠습니까?",
                                "업데이트 확인",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Information);

                            if (r == MessageBoxResult.Yes)
                                System.Diagnostics.Process.Start(url);
                        }
                    });
                }
                catch
                {
                    if (manualClick)
                    {
                        Dispatcher.BeginInvoke((Action)delegate ()
                        {
                            MessageBox.Show(
                                Application.Current.MainWindow,
                                "업데이트 확인 중 오류가 발생했습니다.",
                                "업데이트 확인",
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
                        });
                    }
                }
            });

            thread.IsBackground = true;
            thread.Start();
        }

        // "v0.5.1", "0.5.1.0" 등에서 숫자 버전만 추출해 Version으로 파싱.
        private bool TryParseVersion(string raw, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(raw)) return false;

            string s = raw.Trim().TrimStart('v', 'V');
            int cut = s.IndexOf('-'); // "0.5.1-beta" 같은 접미 제거
            if (cut > 0) s = s.Substring(0, cut);

            return Version.TryParse(s, out version);
        }
    }
}
