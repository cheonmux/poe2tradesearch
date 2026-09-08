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
            bool success = false;
            string krUrl = "https://poe.kakaogames.com/api/trade2/data/stats";
            string enUrl = "https://www.pathofexile.com/api/trade2/data/stats";

            Thread thread = new Thread(() =>
            {
                string krResult = SendHTTPWithRetry(null, krUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(krResult)) return;

                string enResult = SendHTTPWithRetry(null, enUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(enResult)) return;

                PoeData krData = Json.Deserialize<PoeData>(krResult);
                ProcessFilterData(krData, true);
                krData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "FiltersKO.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(krData));
                }

                PoeData enData = Json.Deserialize<PoeData>(enResult);
                ProcessFilterData(enData, false);
                enData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "FiltersEN.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(enData));
                }

                success = true;
            });

            thread.Start();
            thread.Join();

            return success;
        }

        private bool ItemDataUpdate(string path)
        {
            bool success = false;
            string krUrl = "https://poe.kakaogames.com/api/trade2/data/items";
            string enUrl = "https://www.pathofexile.com/api/trade2/data/items";

            Thread thread = new Thread(() =>
            {
                string krResult = SendHTTPWithRetry(null, krUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(krResult)) return;

                string enResult = SendHTTPWithRetry(null, enUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(enResult)) return;

                PoeData krData = Json.Deserialize<PoeData>(krResult);
                krData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "ItemsKO.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(krData));
                }

                PoeData enData = Json.Deserialize<PoeData>(enResult);
                enData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "ItemsEN.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(enData));
                }

                success = true;
            });

            thread.Start();
            thread.Join();

            return success;
        }

        private bool StaticDataUpdate(string path)
        {
            bool success = false;
            string krUrl = "https://poe.kakaogames.com/api/trade2/data/static";
            string enUrl = "https://www.pathofexile.com/api/trade2/data/static";

            Thread thread = new Thread(() =>
            {
                string krResult = SendHTTPWithRetry(null, krUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(krResult)) return;

                string enResult = SendHTTPWithRetry(null, enUrl, 5, 3, 1000);
                if (string.IsNullOrEmpty(enResult)) return;

                PoeData krData = Json.Deserialize<PoeData>(krResult);
                krData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "StaticKO.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(krData));
                }

                PoeData enData = Json.Deserialize<PoeData>(enResult);
                enData.Upddate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                using (StreamWriter writer = new StreamWriter(path + "StaticEN.txt", false, Encoding.UTF8))
                {
                    writer.Write(Json.Serialize<PoeData>(enData));
                }

                success = true;
            });

            thread.Start();
            thread.Join();

            return success;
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
