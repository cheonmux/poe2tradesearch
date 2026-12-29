// 0.5.22 (2026-12-30): 거래소 옵션 목록 자동 갱신 수정
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Poe2TradeSearch
{
    /// <summary>
    /// WinMain.xaml에 대한 상호 작용 논리
    /// </summary>
    public partial class WinMain : Window
    {
        private static IntPtr mMainHwnd;
        private bool mClipboardListenerRegistered = false;
        private static bool mInstalledHotKey = false;
        public static bool mPausedHotKey = false;
        private Thread mGamePadThread;
        private bool mGamePadThreadRunning = false;

        public static DateTime mMouseHookCallbackTime;
        private bool mHotkeyProcBlock = false;
        private bool mClipboardBlock = false;
        private bool mIsProcessingClipboard = false;
        private bool mIsEscHiding = false;
        private volatile bool mLockUpdatePrice = false;
        private HwndSource mHwndSource = null;

        DispatcherTimer mAutoSearchTimer;

        public WinMain()
        {
            InitializeComponent();

            // 거래소/ninja API는 TLS 1.2+ 요구. .NET 4.6 기본값은 구버전 TLS를 포함할 수 있어 명시.
            System.Net.ServicePointManager.SecurityProtocol =
                System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls13;

            Clipboard.Clear();
            mAdministrator = IsAdministrator();
            mAutoSearchTimer = new DispatcherTimer();
            mAutoSearchTimer.Interval = TimeSpan.FromSeconds(1);
            mAutoSearchTimer.Tick += new EventHandler(AutoSearchTimer_Tick);
            tkPriceInfo.Tag = tkPriceInfo.Text = "시세를 검색하려면 클릭해주세요";
            AttachExactRowHandlers();

            // 시세 창에 마우스가 올라가 있으면 자동 숨김 보류.
            // hover 판정은 상태변수 대신 WPF 실시간 속성 this.IsMouseOver를 사용한다(아래 RestartHideTimer/HideTimer_Tick).
            // → MouseEnter/Leave 이벤트 누락으로 보류 상태가 박히는(stuck) 버그를 원천 차단.
            // MouseLeave에서는 보류가 풀렸으니 타이머만 재시작.
            this.MouseLeave += (s, ev) => RestartHideTimer();

            // 입력 필드 편집(키보드 포커스) 중에는 숨김 보류. 포커스가 창 밖으로 나가면 타이머 재시작.
            this.IsKeyboardFocusWithinChanged += (s, ev) =>
            {
                if (this.IsKeyboardFocusWithin)
                    mHideTimer?.Stop();
                else
                    RestartHideTimer();
            };
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            tbVersion.Text = "v" + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

            if (!Setting())
            {
                Application.Current.Shutdown(0xD); //ERROR_INVALID_DATA
                return;
            }

            // 저장된 창 위치 복원 (없으면 XAML 기본값 30,30 유지)
            RestoreWindowPosition();

            // 저장된 UI 배율(글자 크기) 적용
            ApplyUiScale();

            // 저장된 배경색 적용
            ApplyBackgroundColor();
            ApplyTextColor();

            string outString = "";

            if (!LoadData(out outString))
            {
                this.Visibility = Visibility.Hidden;
                Application.Current.Shutdown(0xD); //ERROR_INVALID_DATA
                return;
            }

            /////////////
            RS.ServerType = RS.ServerType == "" ? mConfigData.Options.League : RS.ServerType;
            RS.ServerType = RS.ServerType.Replace(" ", "%20");
            RS.ServerLang = (byte)(mConfigData.Options.TradeServer == 1 ? 1 : 0); // 0=한국(카카오), 1=글로벌

            ComboBox[] cbs = { cbOrbs, cbSplinters, cbCorrupt, cbInfluence1, cbInfluence2 };
            foreach (ComboBox cb in cbs)
            {
                ControlTemplate ct = cb.Template;
                Popup popup = ct.FindName("PART_Popup", cb) as Popup;
                if (popup != null)
                    popup.Placement = PlacementMode.Top;
            }

            Grid input = cbName.Template.FindName("templateRoot", cbName) as Grid;
            if (input != null)
            {
                ToggleButton toggleButton = input.FindName("toggleButton") as ToggleButton;
                if (toggleButton != null)
                {
                    Border border = toggleButton.Template.FindName("templateRoot", toggleButton) as Border;
                    if (border != null)
                    {
                        border.BorderThickness = new Thickness(0, 0, 0, 1);
                        border.Background = System.Windows.Media.Brushes.Transparent;
                    }
                }
            }

            cbName.FontSize = cbOrbs.FontSize + 2;

            foreach (ParserDictionary item in mParserData.Currency.Entries)
            {
                if (item.Hidden == false)
                    cbOrbs.Items.Add(item.Text[0]);
            }
            // 기본값: 엑잘티드 오브
            int exaltedIdx = cbOrbs.Items.IndexOf("엑잘티드 오브");
            cbOrbs.SelectedIndex = exaltedIdx >= 0 ? exaltedIdx : 0;

            UpdateTitle();
            this.Visibility = Visibility.Hidden;

            // poe.ninja 시세 백그라운드 프리로드
            System.Threading.Tasks.Task.Run(() => FetchNinjaPrices());

            // 거래소 데이터가 24시간 지났으면 백그라운드 갱신
            RefreshDataIfStale();

            // 새 버전 확인 (백그라운드, 실패는 조용히 무시)
            CheckUpdate(false);

            // 1시간마다 새 버전과 오래된 거래소 데이터를 확인
            DispatcherTimer updateCheckTimer = new DispatcherTimer();
            updateCheckTimer.Interval = TimeSpan.FromHours(1);
            updateCheckTimer.Tick += (s, ev) =>
            {
                CheckUpdate(false);
                RefreshDataIfStale();
            };
            updateCheckTimer.Start();

            /////////////////
            mMainHwnd = new WindowInteropHelper(this).Handle;
            mHwndSource = HwndSource.FromHwnd(mMainHwnd);
            mHwndSource.AddHook(new HwndSourceHook(WndProc));
            MouseHook.OwnerHwnd = mMainHwnd;

            if (mAdministrator)
            {
                foreach (var item in mConfigData.Shortcuts)
                {
                    if (item.Keycode > 0 && (item.Value ?? "") != "")
                    {
                        if (!mDisableClip && item.Value.ToLower() == "{run}")
                            mDisableClip = true;
                        else if (item.Value.ToLower() == "{close}")
                            closeKeyCode = item.Keycode;
                    }
                }

                // 창 활성화 후킹 사용시 가끔 꼬여서 타이머로 교체
                //InstallRegisterHotKey();
                //EventHook.EventAction += new EventHandler(WinEvent);
                //EventHook.Start();

                // 마우스 훅 상시 등록: 게임 클릭 시 시세 창 자동 숨김 + (옵션) Ctrl+휠 탭 이동
                MouseHook.CtrlWheelEnabled = mConfigData.Options.UseCtrlWheel;
                ckMinTier.IsChecked = mConfigData.Options.SearchMinTier;
                MouseHook.MouseAction += new EventHandler(MouseEvent);
                MouseHook.GameClicked += new EventHandler(GameClickEvent);
                mMouseHookCallbackTime = DateTime.Now;
                MouseHook.Start();

                DispatcherTimer timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(1000);
                timer.Tick += new EventHandler(Timer_Tick);
                timer.Start();
            }

            // 시세 표시 후 N초 뒤 시세 창 자동 숨김 (권한 무관하게 동작). 시간은 설정값(HideDelay).
            mHideTimer = new DispatcherTimer();
            mHideTimer.Tick += new EventHandler(HideTimer_Tick);
            ApplyHideDelay();

            if (!mDisableClip)
            {
                mClipboardListenerRegistered = Native.AddClipboardFormatListener(mMainHwnd);
            }

            if (GamePad.IsConnected())
            {
                mGamePadThreadRunning = true;
                mGamePadThread = new Thread(GamePadPollingLoop);
                mGamePadThread.IsBackground = true;
                mGamePadThread.Start();
            }

            // 활성 거래소 리그 목록 백그라운드 프리페치 및 만료 리그 자동 전환
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool success;
                var list = FetchLeagues(mConfigData?.Options?.TradeServer ?? 0, out success);
                if (success && list != null && list.Count > 0)
                {
                    EnsureValidLeague(list);
                }
            });
        }

        private void Window_Activated(object sender, EventArgs e)
        {

        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            long ip = Native.SetWindowLong(
                helper.Handle,
                Native.GWL_EXSTYLE,
                Native.GetWindowLong(helper.Handle, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE
            );
            btnClose.Background = btnSearch.Background;
            btnClose.Foreground = btnSearch.Foreground;
        }

        private void TbOpt0_0_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!this.IsFocused)
            {
                WindowInteropHelper helper = new WindowInteropHelper(this);
                long ip = Native.SetWindowLong(
                    helper.Handle,
                    Native.GWL_EXSTYLE,
                    Native.GetWindowLong(helper.Handle, Native.GWL_EXSTYLE) & ~Native.WS_EX_NOACTIVATE
                );
                Native.SetForegroundWindow(helper.Handle);
                btnClose.Background = System.Windows.SystemColors.HighlightBrush;
                btnClose.Foreground = System.Windows.SystemColors.HighlightTextBrush;
            }
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            string sEntity;
            string[] exchange = null;

            if (bdExchange.Visibility == Visibility.Visible && cbOrbs.SelectedIndex >= 0)
            {
                exchange = new string[2];

                ParserDictionary exchange_item1 = (!string.IsNullOrEmpty(mItemBaseName.NameKR) ? GetExchangeItem(0, mItemBaseName.NameKR) : null)
                                                  ?? GetExchangeItem(0, mItemBaseName.TypeKR);
                ParserDictionary exchange_item2 = GetExchangeItem(0, (string)cbOrbs.SelectedValue);

                if (exchange_item1 == null || exchange_item2 == null)
                {
                    ForegroundMessage("선택한 교환 아이템 코드가 잘못되었습니다.", "에러", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                exchange[0] = exchange_item1.Id;
                exchange[1] = exchange_item2.Id;

                Process.Start(
                        RS.ExchangeUrl[RS.ServerLang] + RS.ServerType + "/?q="
                        + Uri.EscapeDataString(
                            "{\"exchange\":{\"status\":{\"option\":\"online\"},\"have\":[\"" + exchange[0] + "\"],\"want\":[\"" + exchange[1] + "\"]}}"
                        )
                    );
            }
            else
            {
                sEntity = CreateJson(GetItemOptions(), false);

                if (sEntity == null || sEntity == "")
                {
                    ForegroundMessage("Json 생성을 실패했습니다.", "에러", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (mConfigData.Options.ServerRedirect)
                {
                    Process.Start(RS.TradeApi[RS.ServerLang] + RS.ServerType + "/?redirect&source=" + Uri.EscapeDataString(sEntity));
                }
                else
                {
                    double blockedSec;
                    if (RateLimit.IsBlocked(out blockedSec))
                    {
                        int sec = (int)Math.Ceiling(blockedSec);
                        ForegroundMessage(
                            string.Format("너무 잦은 검색으로 인해 거래소 요청이 일시 제한되었습니다.\n{0}초 후에 다시 시도해주세요. (Rate Limit)", sec),
                            "거래소 요청 제한",
                            MessageBoxButton.OK, MessageBoxImage.Warning
                        );
                        return;
                    }

                    // 응답을 기다리는 동안 UI를 막지 않는다. 버튼은 중복 요청을 막기 위해 잠근다.
                    ItemBaseName searchedItem = mItemBaseName;
                    string request_result = null;
                    btnSearch.IsEnabled = false;
                    try
                    {
                        request_result = await System.Threading.Tasks.Task.Run(() =>
                        {
                            string response = SendHTTP(sEntity, RS.TradeApi[RS.ServerLang] + RS.ServerType, mConfigData.Options.ServerTimeout);
                            if (!string.IsNullOrEmpty(response))
                            {
                                try
                                {
                                    ResultData resultData = Json.Deserialize<ResultData>(response);
                                    // API 응답 id를 브라우저로 열기 전 검증 (URL 조작/명령 탈취 방지)
                                    if (IsSafeTradeId(resultData.ID))
                                        Process.Start(RS.TradeUrl[RS.ServerLang] + RS.ServerType + "/" + resultData.ID);
                                }
                                catch (Exception ex) { AppLog.Write("[BROWSER] 열기 실패: " + ex.Message + "\r\n"); }
                            }
                            return response;
                        });
                    }
                    finally { btnSearch.IsEnabled = true; }

                    if ((request_result ?? "") == "")
                    {
                        if (RateLimit.IsBlocked(out blockedSec))
                        {
                            int sec = (int)Math.Ceiling(blockedSec);
                            ForegroundMessage(
                                string.Format("너무 잦은 검색으로 인해 거래소 요청이 일시 제한되었습니다.\n{0}초 후에 다시 시도해주세요. (Rate Limit)", sec),
                                "거래소 요청 제한",
                                MessageBoxButton.OK, MessageBoxImage.Warning
                            );
                        }
                        else
                        {
                            ForegroundMessage(
                                "현재 거래소 접속이 원활하지 않을 수 있습니다." + '\n'
                                + "한/영 서버의 거래소 접속을 확인 하신후 다시 시도하세요.",
                                "검색 실패",
                                MessageBoxButton.OK, MessageBoxImage.Information
                            );
                        }
                        return;
                    }

                    // 기다리는 사이 다른 아이템을 복사했으면 그 시세 창은 닫지 않는다.
                    if (!ReferenceEquals(searchedItem, mItemBaseName)) return;
                }
            }

            Hide();
        }

        private void Button_Click_1(object sender, RoutedEventArgs e)
        {
            // "최소화" 버튼: 트레이로 숨김 (완전 종료는 창 오른쪽 위 X 버튼에서만).
            SaveWindowPosition(); // 숨김 전 위치 저장
            Hide();
        }

        private void tbVersion_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!string.IsNullOrEmpty(mLatestUpdateUrl))
            {
                MessageBoxResult r = MessageBox.Show(
                    this,
                    "새로운 최신 버전이 있습니다!\n\n최신 리그 데이터 및 버그 수정을 위해 업데이트를 권장합니다.\n지금 다운로드 페이지(GitHub)를 여시겠습니까?",
                    "업데이트 다운로드",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (r == MessageBoxResult.Yes)
                {
                    try { System.Diagnostics.Process.Start(mLatestUpdateUrl); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "오류"); }
                }
            }
            else
            {
                CheckUpdate(true);
            }
        }

        // 현재 창 위치를 Config(Position="Left,Top")에 저장.
        private void SaveWindowPosition()
        {
            try
            {
                if (mConfigData?.Options == null) return;
                // 정상 좌표일 때만 저장 (최소화/숨김 상태의 NaN·음수 비정상값 무시)
                if (double.IsNaN(this.Left) || double.IsNaN(this.Top)) return;
                mConfigData.Options.Position =
                    ((int)this.Left).ToString() + "," + ((int)this.Top).ToString();
                SaveConfig();
            }
            catch { /* 위치 저장 실패는 무시 (UX 비핵심) */ }
        }

        // 저장된 Position을 창 위치로 복원. 화면 밖이면 보정.
        private void RestoreWindowPosition()
        {
            try
            {
                string pos = mConfigData?.Options?.Position;
                if (string.IsNullOrWhiteSpace(pos)) return;

                string[] parts = pos.Split(',');
                if (parts.Length != 2) return;
                if (!int.TryParse(parts[0].Trim(), out int left)) return;
                if (!int.TryParse(parts[1].Trim(), out int top)) return;

                // 가상 화면 경계 안으로 클램프 (모니터 분리/해상도 변경 대비)
                double vLeft = SystemParameters.VirtualScreenLeft;
                double vTop = SystemParameters.VirtualScreenTop;
                double vRight = vLeft + SystemParameters.VirtualScreenWidth;
                double vBottom = vTop + SystemParameters.VirtualScreenHeight;

                // 최소 100px는 화면 안에 보이도록 (완전 화면 밖 방지)
                if (left < vLeft) left = (int)vLeft;
                if (top < vTop) top = (int)vTop;
                if (left > vRight - 100) left = (int)(vRight - 100);
                if (top > vBottom - 100) top = (int)(vBottom - 100);

                this.Left = left;
                this.Top = top;
            }
            catch { /* 복원 실패 시 XAML 기본 위치 사용 */ }
        }

        private void cbAiiCheck_Checked(object sender, RoutedEventArgs e)
        {
            bool is_checked = e.RoutedEvent.Name == "Checked";

            for (int i = 0; i < 10; i++)
            {
                if (((CheckBox)this.FindName("tbOpt" + i + "_2")).IsEnabled == true)
                    ((CheckBox)this.FindName("tbOpt" + i + "_2")).IsChecked = is_checked;
            }
        }

        private void CbOrbs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).Name == "cbOrbs")
            {
                cbSplinters.SelectionChanged -= CbOrbs_SelectionChanged;
                cbSplinters.SelectedIndex = 0;
                cbSplinters.SelectionChanged += CbOrbs_SelectionChanged;
                cbSplinters.FontWeight = FontWeights.Normal;
            }
            else
            {
                cbOrbs.SelectionChanged -= CbOrbs_SelectionChanged;
                cbOrbs.SelectedIndex = 0;
                cbOrbs.SelectionChanged += CbOrbs_SelectionChanged;
                cbOrbs.FontWeight = FontWeights.Normal;
            }

            ((ComboBox)sender).FontWeight = ((ComboBox)sender).SelectedIndex == 0 ? FontWeights.Normal : FontWeights.SemiBold;

            SetSearchButtonText(RS.ServerLang == 0);
            TkPrice_MouseLeftButtonDown(null, null);
        }

        private void TkPrice_Mouse_EnterOrLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // MouseLeave 시 기본색 = 사용자 글자색(AppTextBoxText)
            tkPriceInfo.Foreground = tkPriceCount.Foreground =
                e.RoutedEvent.Name == "MouseEnter" ? System.Windows.SystemColors.HighlightBrush
                : (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["AppTextBoxText"];
        }

        private void TkPrice_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            string[] exchange = null;

            if (bdExchange.Visibility == Visibility.Visible && cbOrbs.SelectedIndex >= 0)
            {
                return; // 화폐 시세는 ninja 캐시에서 자동 표시, 클릭 새로고침 불필요
                exchange = new string[2];

                if (mItemBaseName == null)
                {
                    tkPriceInfo.Text = "아이템을 먼저 복사해주세요.";
                    return;
                }

                ParserDictionary exchange_item1 = (!string.IsNullOrEmpty(mItemBaseName.NameKR) ? GetExchangeItem(0, mItemBaseName.NameKR) : null)
                                                  ?? GetExchangeItem(0, mItemBaseName.TypeKR);
                ParserDictionary exchange_item2 = GetExchangeItem(0, (string)cbOrbs.SelectedValue);

                if (exchange_item1 == null || exchange_item2 == null)
                {
                    liPrice.Items.Clear();
                    tkPriceCount.Text = "";
                    tkPriceInfo.Text = "선택한 교환 아이템 코드가 잘못되었습니다.";
                    cbPriceListTotal.Text = "0/0 검색";
                    return;
                }

                exchange[0] = exchange_item1.Id;
                exchange[1] = exchange_item2.Id;
            }

            UpdatePriceThreadWorker(exchange != null ? null : GetItemOptions(), exchange);
        }

        private void tkPriceInfo_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            tabControl1.SelectedIndex = tabControl1.SelectedIndex == 0 ? 1 : 0;
        }

        // 최저값 검색 토글: 설정에 저장. 파싱 시점(Ctrl+C)에 반영되므로 다음 복사부터 적용.
        private void ckMinTier_Changed(object sender, RoutedEventArgs e)
        {
            if (mConfigData == null) return;
            mConfigData.Options.SearchMinTier = ckMinTier.IsChecked == true;
            SaveConfig();
            if (ckMinTier.IsChecked == true) ckExact.IsChecked = false; // 서로 반대 기능
        }

        // "정확히" 토글: 조건만 바꾸고 검색은 하지 않는다. 자동 체크된 옵션이 많으면 0건이 되기 쉬워,
        // 비교할 옵션을 고른 뒤 시세 글자를 클릭해 검색하게 한다. 설정에는 저장하지 않는다.
        private void ckExact_Changed(object sender, RoutedEventArgs e)
        {
            if (mExactUpdating) return;

            bool isExact = ckExact.IsChecked == true;
            if (isExact)
            {
                ckMinTier.IsChecked = false;
                // 최저값으로 파싱한 행에는 실제 수치가 없으므로 원문을 다시 파싱한다.
                if (mParsedWithMinTier && !string.IsNullOrEmpty(mLastItemText))
                {
                    mSkipAutoSearch = true;
                    try { ItemTextParser(mLastItemText); }
                    finally { mSkipAutoSearch = false; }
                    SetExactChecked(true); // 파싱이 꺼 놓은 체크를 되돌린다
                }
            }
            ApplyExactRows(isExact);
            if (bdExchange.Visibility == Visibility.Visible) return; // 화폐는 옵션 조건이 없다 → 떠 있는 시세를 유지

            // 이전 조건의 결과가 새 조건의 시세로 보이지 않게 지운다.
            mPriceCts?.Cancel();
            mLockUpdatePrice = false;
            mAutoSearchTimer.Stop();
            liPrice.Items.Clear();
            tkPriceCount.Text = "";
            cbPriceListTotal.Text = "0/0 검색";
            tkPriceInfo.Text = isExact ? "클릭하면 정확히 일치하는 시세를 검색합니다" : (string)tkPriceInfo.Tag;
            tkPrice_ReSet(null, null);
        }

        // 사용자가 검색 조건을 바꿨을 때 바로 다시 검색 (자동 검색을 끈 경우와 화폐는 제외)
        private void RestartPriceSearch()
        {
            if (mItemBaseName == null || mConfigData == null || mConfigData.Options.AutoSearchDelay <= 0) return;
            if (this.Visibility != Visibility.Visible || bdExchange.Visibility == Visibility.Visible) return;

            mPriceCts?.Cancel();
            mLockUpdatePrice = false;
            mAutoSearchTimer.Stop();
            mHideTimer?.Stop();
            UpdatePriceThreadWorker(GetItemOptions(), null);
        }

        private void tkPrice_ReSet(object sender, RoutedEventArgs e)
        {
            try
            {
                if (tkPriceCount != null)
                {
                    tkPriceInfo.Foreground = tkPriceCount.Foreground = System.Windows.Media.Brushes.DeepPink;
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("가격 정보 색상 변경 실패: " + ex.Message); }
        }

        private void tabControl1_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (tabControl1.SelectedIndex == 1)
            {
                cbPriceListTotal.Visibility = Visibility.Visible;
                if (tkPriceInfo != null && ((Grid)tkPriceInfo.Parent).Name == "gdTabItem1")
                {
                    gdTabItem1.Children.Remove(tkPriceInfo);
                    gdTabItem1.Children.Remove(tkPriceCount);
                    gdTabItem2.Children.Add(tkPriceInfo);
                    gdTabItem2.Children.Add(tkPriceCount);
                }
                tbHelpText.Text = "매물별 실제 시세 표시";
            }
            else
            {
                cbPriceListTotal.Visibility = Visibility.Hidden;
                if (tkPriceInfo != null && ((Grid)tkPriceInfo.Parent).Name == "gdTabItem2")
                {
                    gdTabItem2.Children.Remove(tkPriceInfo);
                    gdTabItem2.Children.Remove(tkPriceCount);
                    gdTabItem1.Children.Add(tkPriceInfo);
                    gdTabItem1.Children.Add(tkPriceCount);
                }
                Random r = new Random();
                if (r.Next(2) == 1)
                {
                    tbHelpText.Text = "저항 옆 체크시 합산 검색";
                }
                else
                {
                    tbHelpText.Text = "시세 좌클릭은 재검색";
                }
            }
        }

        private void cbName_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SetSearchButtonText(RS.ServerLang == 0);

            // 파싱 중 변경은 핸들러를 떼고 하므로 여기로 오지 않는다.
            if (cbName.SelectedIndex >= 0) RestartPriceSearch();
        }

        private void Button_Click_4(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start("https://buymeacoffee.com/poe2tools?utm_source=poe2tools_app&utm_medium=button&utm_campaign=coffee_support&utm_content=ko_KR");
            }
            catch (Exception)
            {
                ForegroundMessage("링크 열기에 실패했습니다.", "에러", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Button_Click_3(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(Application.Current.MainWindow,
                "일부 기능(단축키·클립보드)은 관리자 권한이 필요합니다." + '\n'
                + "관리자 권한으로 실행하지 않았다면 종료 후 다시 실행해주세요." + '\n' + '\n'
                + "버전: " + GetFileVersion() + " (DATA." + mFilterData[0].Upddate + ")" + '\n' + '\n'
                + "원작: https://github.com/phiDelPark/PoeTradeSearch" + '\n'
                + "POE2 포팅: https://poe2tools.net/" + '\n' + '\n'
                + "시세 보는법:" + '\n'
                + "  6신성 ~ 27신성 = 20신성[8], 14신성[2]" + '\n'
                + "  최저   ~  최고  =  최빈가[건수], 2위[건수]" + '\n' + '\n'
                + "저항 합산: 앞 체크 시 종류 무관 총합 검색 (20+20+20 → 60↑)" + '\n'
                + "           체크 해제 시 각 저항 개별 검색" + '\n' + '\n'
                + "   F2) 은신처로 이동" + '\n'
                + "   F4) 맵 내의 남은 몬스터 수 표시" + '\n'
                + "   F11) 일시 중지" + '\n'
                + "   ESC) 창 최소화" + '\n' + '\n'
                + "리그/검색 옵션은 ⚙ 버튼으로 설정 가능합니다.",
                "POE2 거래소 검색"
                );

            Native.SetForegroundWindow(Native.FindWindow(RS.PoeClass, RS.PoeCaption));
        }

        private void Button_Click_Setting(object sender, RoutedEventArgs e)
        {
            // 현재 {Run} 단축키 항목 찾기
            ConfigShortcut runShortcut = null;
            if (mConfigData.Shortcuts != null)
                runShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower() == "{run}");

            bool useAutoClip = !mDisableClip;
            int currentKeycode = runShortcut?.Keycode ?? 0;
            bool currentCtrl = runShortcut?.Ctrl ?? false;

            int currentHideDelay = mConfigData.Options.HideDelay;

            int hideoutKeycode = 0, remainingKeycode = 0;
            if (mConfigData.Shortcuts != null)
            {
                var hideoutShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower().Contains("/hideout"));
                var remainingShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower().Contains("/remaining"));
                hideoutKeycode = hideoutShortcut?.Keycode ?? 0;
                remainingKeycode = remainingShortcut?.Keycode ?? 0;
            }

            WinSetting dlg = new WinSetting(useAutoClip, currentKeycode, currentCtrl, currentHideDelay, mConfigData.Options.League, mConfigData.Options.TradeServer, mConfigData.Options.UseCtrlWheel, mConfigData.Options.UiScale, mConfigData.Options.GamePadEnabled, mConfigData.Options.GamePadButton, hideoutKeycode, remainingKeycode, mConfigData.Options.BackgroundColor, mConfigData.Options.TextColor, mConfigData.Options.CustomCommands);
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                mConfigData.Options.HideDelay = dlg.HideDelay;
                ApplyHideDelay();
                ApplyShortcutSetting(dlg.UseAutoClip, dlg.CapturedKeycode, dlg.UseCtrl);

                if (mConfigData.Options.League != dlg.League)
                {
                    mConfigData.Options.League = dlg.League;
                    RS.ServerType = dlg.League.Replace(" ", "%20");
                    mNinjaLastFetch = DateTime.MinValue; // 리그 변경 시 캐시 즉시 무효화
                }
                else
                {
                    mConfigData.Options.League = dlg.League;
                    RS.ServerType = dlg.League.Replace(" ", "%20");
                }
                UpdateTitle();

                // 거래소 서버 전환 (0=한국, 1=글로벌)
                mConfigData.Options.TradeServer = dlg.TradeServer;
                RS.ServerLang = (byte)dlg.TradeServer;
                SetSearchButtonText(RS.ServerLang == 0);

                // 훅 자체는 클릭 감지용으로 상시 유지 — 휠 처리만 플래그로 on/off
                mConfigData.Options.UseCtrlWheel = dlg.UseCtrlWheel;
                MouseHook.CtrlWheelEnabled = dlg.UseCtrlWheel;

                mConfigData.Options.UiScale = dlg.UiScale;
                ApplyUiScale();

                mConfigData.Options.GamePadEnabled = dlg.GamePadEnabled;
                mConfigData.Options.GamePadButton = dlg.GamePadButton;

                mConfigData.Options.BackgroundColor = dlg.BackgroundColor;
                ApplyBackgroundColor();

                mConfigData.Options.TextColor = dlg.TextColor;
                ApplyTextColor();

                if (mConfigData.Shortcuts != null)
                {
                    var hideoutShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower().Contains("/hideout"));
                    var remainingShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower().Contains("/remaining"));
                    if (hideoutShortcut != null) hideoutShortcut.Keycode = dlg.HideoutKeycode;
                    if (remainingShortcut != null) remainingShortcut.Keycode = dlg.RemainingKeycode;
                }

                // 커스텀 명령어 반영 및 핫키 재등록 (Shortcuts 유무와 무관)
                mConfigData.Options.CustomCommands = dlg.CustomCommands;
                RemoveRegisterHotKey();
                InstallRegisterHotKey();

                SaveConfig();
            }
        }

        // UI 배율 적용: 루트 Grid에 ScaleTransform → 레이아웃 통째 비례 확대(어긋남 없음).
        // SizeToContent="WidthAndHeight"라 창 크기도 자동 반영.
        private void ApplyUiScale()
        {
            double scale = mConfigData.Options.UiScale;
            if (scale <= 0) scale = 1.0;
            if (rootGrid != null)
                rootGrid.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        }

        private void ApplyBackgroundColor()
        {
            try
            {
                string hex = mConfigData.Options.BackgroundColor;
                if (string.IsNullOrEmpty(hex)) hex = "#F0F0F0";
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var brush = new System.Windows.Media.SolidColorBrush(color);
                brush.Freeze();
                // DynamicResource 한 곳만 갱신하면 XAML에서 {DynamicResource AppBackground} 참조한 모든 요소가
                // 자동 반영된다(순회 불필요, 누락 없음). 동적/미생성 요소도 나중에 바인딩으로 따라옴.
                System.Windows.Application.Current.Resources["AppBackground"] = brush;
                // ListBox(시세 목록)는 템플릿상 DynamicResource 미참조 → 직접 지정.
                if (liPrice != null) liPrice.Background = brush;
            }
            catch { }
        }

        private void ApplyTextColor()
        {
            try
            {
                // 글자색 1단계: 사용자 색은 TextBox 전용 브러시(AppTextBoxText)에만 적용.
                // 그 외 요소(AppText: TextBlock/CheckBox/Label/시세 목록)와 버튼은 검정 고정.
                // 이후 단계에서 요소별로 하나씩 확대 예정.
                string hex = mConfigData.Options.TextColor;
                if (string.IsNullOrEmpty(hex)) hex = "#000000";
                var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                var brush = new System.Windows.Media.SolidColorBrush(color);
                brush.Freeze();
                System.Windows.Application.Current.Resources["AppTextBoxText"] = brush;

                System.Windows.Application.Current.Resources["AppText"] = System.Windows.Media.Brushes.Black;
                // 시세 목록(ListBox) 문자열 아이템은 ListBox.Foreground를 따름 → 사용자 색 직접 지정.
                if (liPrice != null) liPrice.Foreground = brush;
            }
            catch { }
        }

        private static System.Collections.Generic.IEnumerable<T> FindVisualChildren<T>(System.Windows.DependencyObject parent) where T : System.Windows.DependencyObject
        {
            if (parent == null) yield break;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T t) yield return t;
                foreach (var desc in FindVisualChildren<T>(child)) yield return desc;
            }
        }

        private void ApplyShortcutSetting(bool useAutoClip, int keycode, bool useCtrl)
        {
            // 핫키 해제 (재등록을 위해 강제 해제)
            if (mAdministrator)
            {
                mInstalledHotKey = true;
                RemoveRegisterHotKey();
            }

            // {Run} 항목 업데이트
            if (mConfigData.Shortcuts != null)
            {
                ConfigShortcut runShortcut = System.Array.Find(mConfigData.Shortcuts, x => (x.Value ?? "").ToLower() == "{run}");
                if (runShortcut != null)
                {
                    runShortcut.Keycode = useAutoClip ? 0 : keycode;
                    runShortcut.Ctrl = useAutoClip ? false : useCtrl;
                }
            }

            // 클립보드 감지 모드 전환
            bool wasAutoClip = !mDisableClip;
            mDisableClip = !useAutoClip;

            if (useAutoClip && wasAutoClip == false)
            {
                // 수동 → 자동: 클립보드 감시 등록
                if (!mClipboardListenerRegistered)
                    mClipboardListenerRegistered = Native.AddClipboardFormatListener(mMainHwnd);
            }
            else if (!useAutoClip && wasAutoClip)
            {
                // 자동 → 수동: 클립보드 감시 해제
                if (mClipboardListenerRegistered)
                {
                    Native.RemoveClipboardFormatListener(mMainHwnd);
                    mClipboardListenerRegistered = false;
                }
            }

            // Config.txt 저장
            SaveConfig();

            // 핫키 재등록
            if (mAdministrator)
                InstallRegisterHotKey();

            string msg = "설정이 저장되었습니다.";
            if (!mAdministrator && !useAutoClip)
                msg += "\n단축키는 관리자 권한이 없어 작동하지 않습니다.\n프로그램을 관리자 권한으로 다시 실행해주세요.";
            MessageBox.Show(this, msg, "설정 완료");
        }

        private void cbPriceListCount_DropDownOpened(object sender, EventArgs e)
        {
            // 탭 컨트로 뒤에 있어서 Window_Loaded 에서 작동안해 여기서 처리
            if (cbPriceListCount.Tag == null)
            {
                ControlTemplate ct = cbPriceListCount.Template;
                Popup popup = ct.FindName("PART_Popup", cbPriceListCount) as Popup;
                if (popup != null)
                    popup.Placement = PlacementMode.Top;
                cbPriceListCount.Tag = 1;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            int virtualKey = KeyInterop.VirtualKeyFromKey(e.Key);
            if ((closeKeyCode > 0 && virtualKey == closeKeyCode) || (closeKeyCode <= 0 && e.Key == Key.Escape))
            {
                mIsEscHiding = true;
                Close();
                e.Handled = true;
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (mIsEscHiding)
            {
                mIsEscHiding = false;
                e.Cancel = true;
                SaveWindowPosition(); // 숨김 시에도 위치 저장
                Keyboard.ClearFocus();
                this.Visibility = Visibility.Hidden;
                // 자동 시세 검색으로 바뀐 텍스트 닫을때 초기화
                tkPriceCount.Text = "";
                tkPriceInfo.Text = (string)tkPriceInfo.Tag;
                return;
            }

            // 오른쪽 위 X 버튼: 종료 확인 후 완전 종료. (최소화 버튼은 Hide()만 함)
            MessageBoxResult result = MessageBox.Show(this, "프로그램을 종료하시겠습니까?", "종료 확인",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                SaveWindowPosition(); // 종료 전 현재 창 위치 저장
                e.Cancel = false;
                Application.Current.Shutdown();
                return;
            }

            e.Cancel = true;
            SaveWindowPosition(); // 숨김 시에도 위치 저장
            Keyboard.ClearFocus();
            this.Visibility = Visibility.Hidden;
            // 자동 시세 검색으로 바뀐 텍스트 닫을때 초기화
            tkPriceCount.Text = "";
            tkPriceInfo.Text = (string)tkPriceInfo.Tag;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            mGamePadThreadRunning = false;

            // 메시지 훅 해제 (상주 앱 자원 정리)
            if (mHwndSource != null)
            {
                mHwndSource.RemoveHook(new HwndSourceHook(WndProc));
                mHwndSource = null;
            }

            if (mClipboardListenerRegistered)
            {
                Native.RemoveClipboardFormatListener(mMainHwnd);
                mClipboardListenerRegistered = false;
            }

            if (mAdministrator && mConfigData != null)
            {
                if (mInstalledHotKey)
                    RemoveRegisterHotKey();

                if (mConfigData.Options.UseCtrlWheel)
                    MouseHook.Stop();
            }
        }

        private bool mGamePadLTAprevPressed = false;

        private void GamePadPollingLoop()
        {
            while (mGamePadThreadRunning)
            {
                try
                {
                    bool pressed = mConfigData.Options.GamePadEnabled && GamePad.IsLTplusButtonPressed(mConfigData.Options.GamePadButton);

                    if (pressed && !mGamePadLTAprevPressed)
                    {
                        mGamePadLTAprevPressed = true;

                        if (!mPausedHotKey && Native.GetForegroundWindow().Equals(Native.FindWindow(RS.PoeClass, RS.PoeCaption)))
                        {
                            // 1) UI 스레드에서 Ctrl+C 전송만 (블로킹 없음)
                            Dispatcher.Invoke(() =>
                            {
                                mClipboardBlock = true;
                                System.Windows.Forms.SendKeys.SendWait("^{c}");
                            });

                            // 2) 클립보드가 채워질 때까지 대기는 백그라운드 스레드에서 (UI 안 멈춤)
                            Thread.Sleep(300);

                            // 3) UI 스레드에서 클립보드 읽기 + 파싱
                            Dispatcher.Invoke(() =>
                            {
                                try
                                {
                                    if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText) ||
                                        System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.Text))
                                        ItemTextParser(GetClipText(System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText)));
                                }
                                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("클립보드 파싱 실패: " + ex.Message); }
                                mClipboardBlock = false;
                            });
                        }
                    }
                    else if (!pressed)
                    {
                        mGamePadLTAprevPressed = false;
                    }
                }
                catch { }

                Thread.Sleep(100);
            }
        }

        private void UpdateTitle()
        {
            string leagueName = mConfigData?.Options?.League;
            if (string.IsNullOrEmpty(leagueName))
            {
                leagueName = RS.DefaultLeague;
            }
            this.Title = "POE2 거래소 검색 - " + leagueName;
        }

        /// <summary>
        /// 현재 설정된 리그가 공식 활성 리그 목록에 없으면(시즌 종료/만료 등) 최신 시즌으로 자동 전환
        /// </summary>
        private void EnsureValidLeague(List<LeagueEntry> activeLeagues)
        {
            if (activeLeagues == null || activeLeagues.Count == 0) return;

            string currentLeague = mConfigData?.Options?.League;
            if (string.IsNullOrEmpty(currentLeague))
            {
                currentLeague = RS.DefaultLeague;
            }

            // 현재 리그가 공식 활성 목록에 존재하는지 확인 (대소문자 무시)
            bool exists = false;
            foreach (var entry in activeLeagues)
            {
                if (!string.IsNullOrEmpty(entry.Id) && entry.Id.Equals(currentLeague, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    // 공식 Id 대소문자로 정규화
                    if (entry.Id != currentLeague && mConfigData?.Options != null)
                    {
                        mConfigData.Options.League = entry.Id;
                        RS.ServerType = entry.Id.Replace(" ", "%20");
                    }
                    break;
                }
            }

            if (exists) return; // 기존 리그가 여전히 유효하므로 유지

            // 유효하지 않은 경우: 시즌 만료 -> 최신 리그 자동 선정
            bool isHardcore = currentLeague.IndexOf("HC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             currentLeague.IndexOf("Hardcore", StringComparison.OrdinalIgnoreCase) >= 0;

            LeagueEntry target = null;
            if (isHardcore)
            {
                // 최신 하드코어 리그 탐색 (Standard/Hardcore 제외한 HC 리그 우선)
                foreach (var entry in activeLeagues)
                {
                    if (!string.IsNullOrEmpty(entry.Id) &&
                        !entry.Id.Equals("Hardcore", StringComparison.OrdinalIgnoreCase) &&
                        !entry.Id.Equals("Standard", StringComparison.OrdinalIgnoreCase) &&
                        (entry.Id.StartsWith("HC ", StringComparison.OrdinalIgnoreCase) ||
                         entry.Id.IndexOf("HC", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        target = entry;
                        break;
                    }
                }
                // 없으면 영구 Hardcore
                if (target == null)
                {
                    target = activeLeagues.Find(l => "Hardcore".Equals(l.Id, StringComparison.OrdinalIgnoreCase));
                }
            }

            // 일반 리그이거나 하드코어 대상을 못 찾았으면 최신 챌린지 리그(목록 첫 번째 항목)
            if (target == null && activeLeagues.Count > 0)
            {
                target = activeLeagues[0];
            }

            if (target != null && !string.IsNullOrEmpty(target.Id))
            {
                string oldLeague = mConfigData?.Options?.League ?? "";
                string newLeague = target.Id;

                System.Diagnostics.Debug.WriteLine($"[League Auto-Migrate] 만료된 리그 '{oldLeague}' -> 최신 시즌 '{newLeague}'(으)로 자동 전환됨");

                if (mConfigData?.Options != null)
                {
                    mConfigData.Options.League = newLeague;
                }
                RS.ServerType = newLeague.Replace(" ", "%20");
                SaveConfig();

                // UI 스레드에서 창 타이틀 갱신
                Dispatcher.BeginInvoke(new Action(UpdateTitle));

                // ninja 시세 캐시 무효화 및 새 리그로 재조회
                mNinjaLastFetch = DateTime.MinValue;
                System.Threading.Tasks.Task.Run(() => FetchNinjaPrices());
            }
        }
    }
}