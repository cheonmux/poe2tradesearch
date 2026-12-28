using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

namespace Poe2TradeSearch
{
    // 거래소 rate limit 강제 관리자.
    // 거래소가 응답 헤더로 주는 규칙(x-rate-limit-ip)과 현재상태(x-rate-limit-ip-state)를
    // 그대로 믿고, 다음 요청을 언제 보내야 안전한지 계산한다.
    // 헤더 형식: "최대요청:기간초:차단초" (규칙), "현재요청:기간초:차단남은초" (상태)
    internal static class RateLimit
    {
        // 한도의 몇 %까지 채우면 미리 한 박자 쉬는지 (강제 여유).
        private const double SafetyRatio = 0.8;
        // 차단당하지 않으려 추가로 더 기다리는 여유초.
        private const double SafetyPadSeconds = 0.5;

        private class Policy
        {
            public DateTime BlockedUntil = DateTime.MinValue; // 거래소가 차단한 해제 시각
            public DateTime NextSafe = DateTime.MinValue;     // 자체 throttle: 이 시각 후에 보내야 안전
            public string LastRule = "";                      // 디버그/표시용 원본 규칙 문자열
        }

        private static readonly object mLock = new object();
        private static readonly Dictionary<string, Policy> mPolicies = new Dictionary<string, Policy>();
        public static DateTime GlobalBlockedUntil = DateTime.MinValue; // 429 등으로 인한 전역 차단 시각

        private static Policy Get(string policyName)
        {
            if (string.IsNullOrEmpty(policyName)) policyName = "default";
            Policy p;
            if (!mPolicies.TryGetValue(policyName, out p))
            {
                p = new Policy();
                mPolicies[policyName] = p;
            }
            return p;
        }

        // 요청 보내기 전 호출. 안전해질 때까지 필요한 대기초를 반환(0이면 바로 가능).
        // 이 메서드 자체는 대기하지 않는다 — 호출측이 대기/표시 방식을 정한다.
        public static double SecondsToWait(string policyName)
        {
            lock (mLock)
            {
                Policy p = Get(policyName);
                DateTime now = DateTime.UtcNow;
                DateTime until = p.BlockedUntil > p.NextSafe ? p.BlockedUntil : p.NextSafe;
                if (GlobalBlockedUntil > until) until = GlobalBlockedUntil;
                double wait = (until - now).TotalSeconds;
                return wait > 0 ? wait : 0;
            }
        }

        // 특정 정책 또는 전역 차단의 남은 초.
        public static double BlockedSeconds(string policyName)
        {
            lock (mLock)
            {
                DateTime now = DateTime.UtcNow;
                Policy p = Get(policyName);
                DateTime until = p.BlockedUntil > GlobalBlockedUntil ? p.BlockedUntil : GlobalBlockedUntil;
                double wait = (until - now).TotalSeconds;
                return wait > 0 ? wait : 0;
            }
        }

        // 현재 어떤 정책이든(또는 전역) 차단 중인지 확인하고 최대 남은 초 반환
        public static bool IsBlocked(out double remainSeconds)
        {
            lock (mLock)
            {
                DateTime now = DateTime.UtcNow;
                double maxWait = 0;
                if (GlobalBlockedUntil > now)
                    maxWait = (GlobalBlockedUntil - now).TotalSeconds;

                foreach (var kvp in mPolicies)
                {
                    double wait = (kvp.Value.BlockedUntil - now).TotalSeconds;
                    if (wait > maxWait) maxWait = wait;
                }

                remainSeconds = maxWait > 0 ? maxWait : 0;
                return remainSeconds > 0;
            }
        }

        // 응답 헤더를 먹여 상태 갱신. SendHTTP / fetch 응답 직후 호출.
        // ruleHeader  = x-rate-limit-ip      (예: "5:10:60,15:60:300,30:300:1800")
        // stateHeader = x-rate-limit-ip-state(예: "4:10:0,1:60:0,1:300:0")
        // retryAfter  = 429 응답의 Retry-After 초 (없으면 null)
        // is429       = 429 Too Many Requests 응답 여부
        public static void Update(string policyName, string ruleHeader, string stateHeader, string retryAfter, bool is429 = false)
        {
            lock (mLock)
            {
                Policy p = Get(policyName);
                DateTime now = DateTime.UtcNow;
                double blockDuration = 0;

                // 429: 거래소가 명시한 Retry-After를 우선 사용.
                if (!string.IsNullOrEmpty(retryAfter))
                {
                    double ra;
                    if (double.TryParse(retryAfter.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out ra) && ra > 0)
                    {
                        blockDuration = ra;
                    }
                }

                if (!string.IsNullOrEmpty(ruleHeader) && !string.IsNullOrEmpty(stateHeader))
                {
                    p.LastRule = ruleHeader;
                    string[] rules = ruleHeader.Split(',');
                    string[] states = stateHeader.Split(',');
                    int n = Math.Min(rules.Length, states.Length);

                    for (int i = 0; i < n; i++)
                    {
                        int rMax, rPeriod, rBlock;
                        int sCur, sPeriod, sBlocked;
                        if (!ParseTriple(rules[i], out rMax, out rPeriod, out rBlock)) continue;
                        if (!ParseTriple(states[i], out sCur, out sPeriod, out sBlocked)) continue;
                        if (rMax <= 0 || rPeriod <= 0) continue;

                        // 이미 차단당한 규칙: 차단남은초 만큼 대기.
                        if (sBlocked > 0 && sBlocked > blockDuration)
                        {
                            blockDuration = sBlocked;
                        }

                        // 한도 근접: 이번 창에서 안전선(80%) 넘었으면 창이 끝날 때까지 한 박자 쉰다.
                        // 창이 풀리는 시점을 정확히 알 수 없으므로 기간만큼 보수적으로 미룬다.
                        if (sCur >= Math.Max(1, (int)Math.Floor(rMax * SafetyRatio)))
                        {
                            DateTime safeAt = now.AddSeconds((double)rPeriod / rMax + SafetyPadSeconds);
                            if (safeAt > p.NextSafe) p.NextSafe = safeAt;
                        }
                    }
                }

                // 429 응답인데도 헤더에서 차단 시간을 얻지 못한 경우 기본 60초 설정
                if (is429 && blockDuration <= 0)
                {
                    blockDuration = 60;
                }

                if (blockDuration > 0)
                {
                    DateTime blockEnd = now.AddSeconds(blockDuration + SafetyPadSeconds);
                    if (blockEnd > p.BlockedUntil) p.BlockedUntil = blockEnd;
                    if (blockEnd > GlobalBlockedUntil) GlobalBlockedUntil = blockEnd;
                }
                else if (!is429)
                {
                    if (now >= p.BlockedUntil) p.BlockedUntil = DateTime.MinValue;
                    if (now >= GlobalBlockedUntil) GlobalBlockedUntil = DateTime.MinValue;
                }
            }
        }

        private static bool ParseTriple(string s, out int a, out int b, out int c)
        {
            a = b = c = 0;
            if (string.IsNullOrEmpty(s)) return false;
            string[] parts = s.Trim().Split(':');
            if (parts.Length < 3) return false;
            return int.TryParse(parts[0], out a)
                && int.TryParse(parts[1], out b)
                && int.TryParse(parts[2], out c);
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll")] internal static extern bool AddClipboardFormatListener(IntPtr hWnd);

        [DllImport("user32.dll")] internal static extern bool RemoveClipboardFormatListener(IntPtr hWnd);

        internal const int WM_CLIPBOARDUPDATE = 0x031D;
        internal const int WM_SYSCOMMAND = 0x0112;
        internal const int SC_MINIMIZE = 0xF020;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindowEx(IntPtr parenthWnd, IntPtr childAfter, string lpClassName, string lpWindowName);

        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(System.Drawing.Point point);

        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);

        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;        // x position of upper-left corner
            public int Top;         // y position of upper-left corner
            public int Right;       // x position of lower-right corner
            public int Bottom;      // y position of lower-right corner
        }
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        internal const int GWL_EXSTYLE = -20;
        internal const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        // SendInput: IME 상태와 무관하게 문자를 직접 주입 (한글 자판에서 영문 명령어가 한글로 입력되는 문제 회피)
        // INPUT 공용체: KEYBDINPUT만 사용하지만, MOUSEINPUT(가장 큰 멤버)에 맞춰 크기를 확보해야
        // x86/x64 모두에서 SendInput이 올바른 cbSize를 받는다. MOUSEINPUT을 직접 임베드해 정확한 크기 보장.
        [StructLayout(LayoutKind.Explicit)]
        internal struct INPUTUNION
        {
            [FieldOffset(0)] internal MOUSEINPUT mi;
            [FieldOffset(0)] internal KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct INPUT
        {
            internal uint type;
            internal INPUTUNION u;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MOUSEINPUT
        {
            internal int dx;
            internal int dy;
            internal uint mouseData;
            internal uint dwFlags;
            internal uint time;
            internal IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KEYBDINPUT
        {
            internal ushort wVk;
            internal ushort wScan;
            internal uint dwFlags;
            internal uint time;
            internal IntPtr dwExtraInfo;
        }

        internal const uint INPUT_KEYBOARD = 1;
        internal const uint KEYEVENTF_KEYUP = 0x0002;
        internal const uint KEYEVENTF_UNICODE = 0x0004;
        internal const ushort VK_RETURN = 0x0D;

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        // Enter → 명령어 본문(유니코드 직접 주입) → Enter. IME 우회.
        internal static void SendChatCommand(string command)
        {
            if (string.IsNullOrEmpty(command)) return;

            var list = new System.Collections.Generic.List<INPUT>();
            AddKey(list, VK_RETURN, '\0', false);            // 채팅 열기
            AddKey(list, VK_RETURN, '\0', true);
            foreach (char c in command)
            {
                AddKey(list, 0, c, false);                   // 유니코드 문자 down
                AddKey(list, 0, c, true);                    // up
            }
            AddKey(list, VK_RETURN, '\0', false);            // 전송
            AddKey(list, VK_RETURN, '\0', true);

            INPUT[] inputs = list.ToArray();
            SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf(typeof(INPUT)));
        }

        private static void AddKey(System.Collections.Generic.List<INPUT> list, ushort vk, char unicode, bool keyUp)
        {
            uint flags = 0;
            ushort scan = 0;
            if (vk == 0) { flags |= KEYEVENTF_UNICODE; scan = unicode; }  // 유니코드 주입: wVk=0, wScan=문자
            if (keyUp) flags |= KEYEVENTF_KEYUP;
            list.Add(new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero } }
            });
        }

        /*
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr proccess);
        [DllImport("user32.dll")] internal static extern IntPtr GetKeyboardLayout(uint thread);
        */

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string lpModuleName);

        internal const int WH_MOUSE_LL = 14;

        internal delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] internal static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")] internal static extern short GetKeyState(int nVirtKey);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int nVirtKey);
    }

    internal static class GamePad
    {
        private const uint XINPUT_GAMEPAD_LEFT_THUMB = 0x0040;
        private const uint XINPUT_GAMEPAD_RIGHT_THUMB = 0x0080;
        private const uint XINPUT_GAMEPAD_A = 0x1000;
        private const uint XINPUT_GAMEPAD_B = 0x2000;
        private const uint XINPUT_GAMEPAD_X = 0x4000;
        private const uint XINPUT_GAMEPAD_Y = 0x8000;
        private const byte XINPUT_GAMEPAD_TRIGGER_THRESHOLD = 30;

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "#100")]
        private static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);

        internal static bool IsLTplusButtonPressed(string button = "RT + A", uint controllerIndex = 0)
        {
            XINPUT_STATE state;
            if (XInputGetState(controllerIndex, out state) != 0)
                return false;

            // 단독 키 (RT 없이 스틱 클릭만으로 감지)
            if (button == "L3 (단독)" || button == "L3" || button == "LS")
            {
                return (state.Gamepad.wButtons & XINPUT_GAMEPAD_LEFT_THUMB) != 0;
            }
            if (button == "R3 (단독)" || button == "R3" || button == "RS")
            {
                return (state.Gamepad.wButtons & XINPUT_GAMEPAD_RIGHT_THUMB) != 0;
            }

            // RT 조합 키 (RT가 일정 이상 눌려 있어야 함)
            bool rtPressed = state.Gamepad.bRightTrigger > XINPUT_GAMEPAD_TRIGGER_THRESHOLD;
            if (!rtPressed) return false;

            uint mask;
            string key = (button ?? "").Replace("RT + ", "").Trim();
            switch (key)
            {
                case "B": mask = XINPUT_GAMEPAD_B; break;
                case "X": mask = XINPUT_GAMEPAD_X; break;
                case "Y": mask = XINPUT_GAMEPAD_Y; break;
                case "L3":
                case "LS": mask = XINPUT_GAMEPAD_LEFT_THUMB; break;
                case "R3":
                case "RS": mask = XINPUT_GAMEPAD_RIGHT_THUMB; break;
                default:  mask = XINPUT_GAMEPAD_A; break;
            }
            return (state.Gamepad.wButtons & mask) != 0;
        }

        internal static bool IsConnected(uint controllerIndex = 0)
        {
            XINPUT_STATE state;
            return XInputGetState(controllerIndex, out state) == 0;
        }
    }

    internal static class Json
    {
        internal static string Serialize<T>(object obj) where T : class
        {
            DataContractJsonSerializer dcsJson = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream mS = new MemoryStream())
            {
                dcsJson.WriteObject(mS, obj);
                return Encoding.UTF8.GetString(mS.ToArray());
            }
        }

        internal static T Deserialize<T>(string strData) where T : class
        {
            DataContractJsonSerializer dcsJson = new DataContractJsonSerializer(typeof(T));
            byte[] byteArray = Encoding.UTF8.GetBytes(strData);
            using (MemoryStream mS = new MemoryStream(byteArray))
            {
                return (dcsJson.ReadObject(mS) as T);
            }
        }
    }

    public partial class WinMain : Window
    {
        // 거래소 API가 반환한 id(검색 id / listing id)를 URL·Process.Start에 쓰기 전 검증.
        // ID 형식을 좁히지 않고, URL 조작/명령 탈취에 쓰일 수 있는 위험 문자만 거부한다.
        // (정상 ID는 영숫자+_-.= 등이라 통과 → 오탐 없음)
        internal static bool IsSafeTradeId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (id.Length > 1000) return false;
            foreach (char c in id)
            {
                // 제어문자 거부
                if (char.IsControl(c)) return false;
                // URL 구조/스킴/공백 조작 문자 거부
                if (c == '/' || c == '\\' || c == ':' || c == '?' || c == '#' ||
                    c == '&' || c == '%' || c == ' ' || c == '"' || c == '\'' ||
                    c == '<' || c == '>' || c == '@')
                    return false;
            }
            return true;
        }

        internal bool IsAdministrator()
        {
            var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        private string GetFileVersion()
        {
            System.Reflection.Assembly assembly = System.Reflection.Assembly.GetExecutingAssembly();
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(assembly.Location);
            // ProductVersion = AssemblyInformationalVersion ("0.5.1", 3단위). 없으면 FileVersion 폴백.
            return string.IsNullOrEmpty(fvi.ProductVersion) ? fvi.FileVersion : fvi.ProductVersion;
        }

        // poe.ninja 시세 캐시 (화폐 id → divine 가치)
        // volatile: 백그라운드 FetchNinjaPrices의 참조 교체와 UI 스레드 읽기 사이 가시성 보장.
        // (Dictionary는 교체 후 변경하지 않으므로 참조만 원자적으로 바꾸면 안전. double은 volatile 불가라 제외)
        private volatile Dictionary<string, double> mNinjaCache = new Dictionary<string, double>();
        private double mNinjaExaltedRate = 1.0;
        private DateTime mNinjaLastFetch = DateTime.MinValue;
        private DateTime mNinjaLastFailure = DateTime.MinValue;
        private string mNinjaCacheLeague = null;
        private readonly object mNinjaFetchLock = new object();
        private const int NinjaParallel = 4;
        private const int NinjaCacheMinutes = 30;
        private const int NinjaRetrySeconds = 60;
        private static readonly string[] NinjaTypes = { "Currency", "Runes", "Expedition", "Verisium", "Essences", "SoulCores", "Fragments", "Breach", "UncutGems", "Idols", "LineageSupportGems", "Delirium", "Abyss", "Ritual", "Forgemarks" };

        // 공식 거래소 API(/api/trade2/data/leagues)를 호출하여 활성 POE2 리그 목록을 가져옴.
        internal static List<LeagueEntry> FetchLeagues(int tradeServer = 0)
        {
            bool dummy;
            return FetchLeagues(tradeServer, out dummy);
        }

        // 공식 거래소 API 호출 및 성공 여부 반환 (네트워크 오류 등으로 인한 폴백 사용 시 isSuccess = false)
        internal static List<LeagueEntry> FetchLeagues(int tradeServer, out bool isSuccess)
        {
            isSuccess = false;
            try
            {
                int serverIdx = (tradeServer == 1) ? 1 : 0;
                string url = RS.LeaguesApi[serverIdx];
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(new Uri(url));
                request.CookieContainer = new CookieContainer();
                request.UserAgent = RS.UserAgent;
                request.Timeout = 5000;
                request.Method = WebRequestMethods.Http.Get;

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader streamReader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    string json = streamReader.ReadToEnd();
                    LeagueResult data = Json.Deserialize<LeagueResult>(json);
                    if (data?.Result != null && data.Result.Length > 0)
                    {
                        var list = new List<LeagueEntry>(data.Result);
                        RS.ActiveLeagues = list;
                        isSuccess = true;
                        return list;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("FetchLeagues 실패: " + ex.Message);
            }
            return RS.ActiveLeagues != null && RS.ActiveLeagues.Count > 0 ? RS.ActiveLeagues : GetFallbackLeagues();
        }

        // 네트워크 불가 시 사용할 기본 리그 목록 폴백
        internal static List<LeagueEntry> GetFallbackLeagues()
        {
            return new List<LeagueEntry>
            {
                new LeagueEntry { Id = "Forbidden Rites", Text = "금단의 의식" },
                new LeagueEntry { Id = "HC Forbidden Rites", Text = "HC Forbidden Rites" },
                new LeagueEntry { Id = "Runes of Aldur", Text = "알두르의 룬" },
                new LeagueEntry { Id = "HC Runes of Aldur", Text = "HC Runes of Aldur" },
                new LeagueEntry { Id = "Standard", Text = "스탠다드" },
                new LeagueEntry { Id = "Hardcore", Text = "하드코어" }
            };
        }

        // 캐시가 유효하면 바로 돌아온다. 동시에 호출돼도 한 번만 받는다 (백그라운드 스레드 전용).
        private void FetchNinjaPrices()
        {
            lock (mNinjaFetchLock)
            {
                string league = mConfigData?.Options?.League ?? RS.DefaultLeague;
                bool sameLeague = mNinjaCacheLeague == league;
                DateTime now = DateTime.Now;
                if (sameLeague && mNinjaCache.Count > 0 && (now - mNinjaLastFetch).TotalMinutes <= NinjaCacheMinutes) return;
                // 접속 장애 때 화폐를 복사할 때마다 기다리지 않도록, 실패 직후에는 잠시 재시도하지 않는다.
                if (sameLeague && (now - mNinjaLastFailure).TotalSeconds < NinjaRetrySeconds) return;

                if (!sameLeague)
                {
                    mNinjaCache = new Dictionary<string, double>();
                    mNinjaCacheLeague = league;
                }

                const string baseUrl = "https://poe.ninja/poe2/api/economy/exchange/current/overview";
                string encodedLeague = Uri.EscapeDataString(league);
                // .NET Framework는 서버당 동시 연결이 기본 2개다.
                ServicePointManager.FindServicePoint(new Uri(baseUrl)).ConnectionLimit = NinjaParallel;

                var results = new System.Collections.Concurrent.ConcurrentBag<NinjaOverviewData>();
                int failures = 0;
                System.Threading.Tasks.Parallel.ForEach(
                    NinjaTypes,
                    new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = NinjaParallel },
                    type =>
                    {
                        // 처음부터 전부 실패하면 접속 장애로 보고 나머지는 건너뛴다.
                        if (results.IsEmpty && Volatile.Read(ref failures) >= NinjaParallel) return;
                        try
                        {
                            string json = SendHTTP(null, baseUrl + "?league=" + encodedLeague + "&type=" + type, 5);
                            NinjaOverviewData data = string.IsNullOrEmpty(json) ? null : Json.Deserialize<NinjaOverviewData>(json);
                            if (data != null) { results.Add(data); return; }
                        }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("FetchNinjaPrices: " + ex.Message); }
                        Interlocked.Increment(ref failures);
                    });

                // 일부 종류만 실패하면 그 종류는 같은 리그의 이전 시세를 유지한다.
                var newCache = new Dictionary<string, double>(mNinjaCache, StringComparer.OrdinalIgnoreCase);
                bool updated = false;
                foreach (NinjaOverviewData data in results)
                {
                    if (data.Core?.Rates != null && data.Core.Rates.Exalted > 0)
                        mNinjaExaltedRate = data.Core.Rates.Exalted;
                    if (data.Lines == null) continue;
                    foreach (var line in data.Lines)
                    {
                        if (line.Id == null || line.PrimaryValue <= 0) continue;
                        newCache[line.Id] = line.PrimaryValue;
                        updated = true;
                    }

                    // 이름이 바뀐 아이템은 ninja의 id가 옛 이름으로 남고, 거래소 ID와 같은 새 이름은 detailsId에만 있다.
                    // (예: 혈귀 실낱 id=crimson-leather, detailsId=sanguar-thread)
                    if (data.Items == null) continue;
                    foreach (NinjaItem item in data.Items)
                    {
                        if (item.Id == null || string.IsNullOrEmpty(item.DetailsId) || item.DetailsId == item.Id) continue;
                        NinjaLine line = Array.Find(data.Lines, x => x.Id == item.Id);
                        if (line != null && line.PrimaryValue > 0) newCache[item.DetailsId] = line.PrimaryValue;
                    }
                }

                if (updated)
                {
                    mNinjaCache = newCache;
                    mNinjaLastFetch = DateTime.Now;
                }
                else
                {
                    mNinjaLastFailure = DateTime.Now;
                }
            }
        }

        // id로 ninja 시세 조회 (divine 기준), 없으면 -1
        private double GetNinjaDivineValue(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            if (mNinjaCache.TryGetValue(id, out double val)) return val;
            return -1;
        }

        private double StrToDouble(string s, double def = 0)
        {
            if ((s ?? "") != "")
            {
                try
                {
                    // 소수점은 항상 '.' (InvariantCulture). 한국 로케일에서 ',' 로 오해되는 것 방지.
                    def = double.Parse(s, NumberStyles.Any, CultureInfo.InvariantCulture);
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("StrToDouble 파싱 실패('" + s + "'): " + ex.Message); }
            }

            return def;
        }

        // "4-1,305 (lightning), 10-20 (cold)" → 최소+최대의 합.
        // 1,000 이상은 천 단위 쉼표가 붙으므로 먼저 뗀다. 원소 구분 쉼표는 뒤에 공백이 있어 남는다.
        private double DamageToDPS(string damage)
        {
            double dps = 0;
            try
            {
                string text = Regex.Replace(damage ?? "", @"\([^)]*\)", "");
                text = Regex.Replace(text, @"(?<=[0-9]),(?=[0-9]{3})", "");
                foreach (Match m in Regex.Matches(text, @"([0-9]+)\s*-\s*([0-9]+)"))
                    dps += double.Parse(m.Groups[1].Value) + double.Parse(m.Groups[2].Value);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("DamageToDPS 파싱 실패: " + ex.Message); }
            return dps;
        }

        private string SendHTTP(string entity, string urlString, int timeout = 5)
        {
            string result = "";

            try
            {
                // WebClient 코드는 테스트할게 있어 만들어둔 코드...
                if (timeout == 0)
                {
                    using (WebClient webClient = new WebClient())
                    {
                        webClient.Encoding = UTF8Encoding.UTF8;

                        if (entity == null)
                        {
                            result = webClient.DownloadString(urlString);
                        }
                        else
                        {
                            webClient.Headers[HttpRequestHeader.ContentType] = "application/json";
                            result = webClient.UploadString(urlString, entity);
                        }
                    }
                }
                else
                {
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(new Uri(urlString));
                    request.CookieContainer = new CookieContainer();
                    request.UserAgent = RS.UserAgent;
                    request.Timeout = timeout * 1000;

                    if (entity == null)
                    {
                        request.Method = WebRequestMethods.Http.Get;
                    }
                    else
                    {
                        request.Accept = "application/json";
                        request.ContentType = "application/json; charset=UTF-8";
                        request.Method = WebRequestMethods.Http.Post;

                        byte[] data = Encoding.UTF8.GetBytes(entity);
                        request.ContentLength = data.Length;
                        using (Stream reqStream = request.GetRequestStream())
                            reqStream.Write(data, 0, data.Length);
                    }

                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (StreamReader streamReader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        CaptureRateLimit(response);
                        result = streamReader.ReadToEnd();
                    }
                }
            }
            catch (WebException wex)
            {
                // 429(또는 거래소 차단) 응답도 헤더를 읽어 차단 시각을 반영한다.
                // using으로 응답을 닫아 연결 풀 고갈 방지 (429 반복 시 중요).
                string status = "?";
                using (HttpWebResponse resp = wex.Response as HttpWebResponse)
                {
                    if (resp != null)
                    {
                        CaptureRateLimit(resp);
                        status = ((int)resp.StatusCode).ToString();
                    }
                }

                AppLog.Write(string.Format("[SENDHTTP] {0} STATUS:{1} URL:{2}\r\nERR:{3}\r\nBODY:{4}\r\n\r\n",
                    wex.GetType().Name, status, urlString, wex.Message, entity ?? "null"));
                return null;
            }
            catch (Exception ex)
            {
                AppLog.Write(string.Format("[SENDHTTP] {0} URL:{1}\r\nERR:{2}\r\nBODY:{3}\r\n\r\n", ex.GetType().Name, urlString, ex.Message, entity ?? "null"));
                return null;
            }

            return result;
        }

        // 응답에서 rate limit 헤더를 뽑아 RateLimit 관리자에 먹인다.
        // 정책명(x-rate-limit-policy)을 키로 쓰므로 search/fetch가 자동 분리된다.
        internal static void CaptureRateLimit(HttpWebResponse response)
        {
            try
            {
                if (response == null) return;
                // poe.ninja 등 다른 사이트의 제한이 거래소 검색까지 막지 않도록 거래소 응답만 반영한다.
                string host = response.ResponseUri?.Host ?? "";
                if (!host.EndsWith("kakaogames.com") && !host.EndsWith("pathofexile.com")) return;
                bool is429 = (int)response.StatusCode == 429;
                string policy = response.Headers["x-rate-limit-policy"];
                string rule = response.Headers["x-rate-limit-ip"];
                string state = response.Headers["x-rate-limit-ip-state"];
                if (string.IsNullOrEmpty(rule))
                {
                    rule = response.Headers["x-rate-limit-account"] ?? response.Headers["x-rate-limit-client"];
                    state = response.Headers["x-rate-limit-account-state"] ?? response.Headers["x-rate-limit-client-state"];
                }
                string retry = response.Headers["Retry-After"];
                if (string.IsNullOrEmpty(policy)) policy = "default";
                RateLimit.Update(policy, rule, state, retry, is429);
            }
            catch { /* 헤더 파싱 실패는 무시 — limit 보호만 약해질 뿐 */ }
        }

        private string GetLapsedTime(string utc)
        {
            string timeString = string.Empty;

            DateTime dateTime = DateTime.ParseExact(utc,
                                           new string[] { "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:sszzz" },
                                           CultureInfo.InvariantCulture,
                                           DateTimeStyles.AdjustToUniversal);

            //   dateTime = Convert.ToDateTime(dateTime, new CultureInfo("ko-KR"));
            TimeSpan ts = DateTime.UtcNow.Subtract(dateTime);

            int DayPeriod = Math.Abs(ts.Days);

            if (DayPeriod < 1)
            {
                int HourPeriod = Math.Abs(ts.Hours);

                if (HourPeriod < 1)
                {
                    int MinutePeriod = Math.Abs(ts.Minutes);
                    if (MinutePeriod < 1)
                    {
                        int SecondPeriod = Math.Abs(ts.Seconds);
                        return " * " + SecondPeriod.ToString().PadLeft(2, '\u2000') + "초전";
                    }
                    else
                    {
                        return " * " + MinutePeriod.ToString().PadLeft(2, '\u2000')  + "분전";
                    }
                }
                else
                {
                    return " - " + HourPeriod.ToString().PadLeft(2, '\u2000') + "시전";
                }
            }
            else if ((DayPeriod > 0) && (DayPeriod < 7))
            {
                return " ? " + DayPeriod.ToString().PadLeft(2, '\u2000') + "일전";
            }
            else if (DayPeriod == 7)
            {
                return " ? " + "1".PadLeft(2, '\u2000') + "주전";
            }
            else
            {
                return dateTime.ToString("yyyy년 MM월 dd일");
            }
        }

        private string GetClipText(bool isUnicode)
        {
            return Clipboard.GetText(isUnicode ? TextDataFormat.UnicodeText : TextDataFormat.Text);
        }

        private void SetClipText(string text, TextDataFormat textDataFormat)
        {
            var ClipboardThread = new Thread(() =>
            {
                for (int i = 0; i < 10; i++)
                {
                    try
                    {
                        Clipboard.SetText(text, textDataFormat);
                        return;
                    }
                    catch { }
                    Thread.Sleep(10);
                }
            });
            ClipboardThread.SetApartmentState(ApartmentState.STA);
            ClipboardThread.IsBackground = true; // 앱 종료 방해 + 스레드 누적 방지
            ClipboardThread.Start();
        }

        private void ForegroundMessage(string message, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            MessageBox.Show(Application.Current.MainWindow, message, caption, button, icon);
            Native.SetForegroundWindow(Native.FindWindow(RS.PoeClass, RS.PoeCaption));
        }
    }

    /// <summary>
    /// exe 옆 .log 파일 기록. 여러 스레드가 동시에 쓰거나 파일이 잠겨 있어도 예외를 밖으로 내보내지 않는다.
    /// (작업 스레드의 catch 안에서 로그 쓰기가 실패하면 앱 전체가 종료된다)
    /// </summary>
    internal static class AppLog
    {
        private static readonly object sLock = new object();

        private static string LogPath =>
            System.IO.Path.ChangeExtension(System.Reflection.Assembly.GetExecutingAssembly().Location, ".log");

        internal static void Write(string text)
        {
            try
            {
                lock (sLock)
                    System.IO.File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text);
            }
            catch { }
        }

        // 직전 실행의 로그를 .prev.log로 하나 보관한다. 그냥 지우면 비정상 종료 후 재실행 때 원인이 사라진다.
        internal static void RotateOnStartup()
        {
            try
            {
                if (!System.IO.File.Exists(LogPath)) return;
                string prevPath = System.IO.Path.ChangeExtension(LogPath, ".prev.log");
                System.IO.File.Delete(prevPath);
                System.IO.File.Move(LogPath, prevPath);
            }
            catch { }
        }
    }

    internal static class MouseHook
    {
        internal static event EventHandler MouseAction = delegate { };

        // 게임(POE2) 클릭 감지 — 시세 창 자동 내림용. 훅 설치 스레드(UI)에서 발생.
        internal static event EventHandler GameClicked = delegate { };

        // 시세 창(자기 자신) hwnd — 이 창 위 클릭은 GameClicked 대상에서 제외
        internal static IntPtr OwnerHwnd = IntPtr.Zero;

        // Ctrl+휠 창고 탭 이동 on/off — 훅은 클릭 감지용으로 상시 동작하므로 휠 처리만 이 플래그로 게이트
        internal static bool CtrlWheelEnabled = false;

        // 훅은 전용 스레드에서 돈다. UI 스레드에 걸면 파싱·네트워크 대기로 UI가 멈출 때 PC 전체의 마우스가 끊긴다.
        // 따라서 MouseAction/GameClicked도 훅 스레드에서 발생한다 (구독 쪽에서 UI 스레드로 넘길 것).
        private static System.Windows.Threading.Dispatcher _hookDispatcher = null;
        private static Thread _hookThread = null;

        internal static void Start()
        {
            Stop();

            using (var ready = new ManualResetEventSlim())
            {
                var thread = new Thread(() =>
                {
                    var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                    IntPtr hookId = IntPtr.Zero;
                    try { hookId = SetHook(_proc); }
                    catch (Exception ex) { AppLog.Write("[MOUSEHOOK] " + ex.Message + "\r\n"); }
                    _hookDispatcher = dispatcher;
                    ready.Set();
                    try { System.Windows.Threading.Dispatcher.Run(); } // 저수준 훅은 메시지 루프가 있어야 호출된다
                    finally { if (hookId != IntPtr.Zero) Native.UnhookWindowsHookEx(hookId); }
                });
                thread.IsBackground = true;
                thread.Priority = ThreadPriority.AboveNormal;
                thread.Start();
                _hookThread = thread;
                ready.Wait();
            }
        }

        internal static void Stop()
        {
            if (_hookDispatcher == null) return;
            _hookDispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Send);
            _hookThread.Join(200); // 새 훅과 겹쳐 같은 클릭이 두 번 처리되지 않게
            _hookDispatcher = null;
            _hookThread = null;
        }

        private static Native.LowLevelMouseProc _proc = HookCallback;

        private static IntPtr SetHook(Native.LowLevelMouseProc proc)
        {
            using (var curProcess = System.Diagnostics.Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
                return Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(curModule.ModuleName), 0);
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                if (CtrlWheelEnabled &&
                    (MouseMessages)wParam == MouseMessages.WM_MOUSEWHEEL &&
                    (Native.GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0) // GetKeyState는 키 입력을 받지 않는 훅 스레드에서 갱신되지 않는다
                {
                    if (Native.GetForegroundWindow().Equals(Native.FindWindow(RS.PoeClass, RS.PoeCaption)))
                    {
                        try
                        {
                            var hookStruct = (MSLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                            int zDelta = (short)(hookStruct.mouseData >> 0x10);
                            MouseAction(null, new MouseEventArgs { zDelta = zDelta });
                        }
                        catch { }
                        return new IntPtr(1);
                    }
                }
                else if ((MouseMessages)wParam == MouseMessages.WM_LBUTTONDOWN && OwnerHwnd != IntPtr.Zero)
                {
                    // POE2가 포그라운드인 상태에서 시세 창이 아닌 곳(=게임 화면)을 클릭 → 시세 창 내림 신호.
                    // 포그라운드 전환 이벤트가 아닌 클릭 자체를 신호로 쓰므로 창 표시 직후 오발동이 없다.
                    if (Native.GetForegroundWindow().Equals(Native.FindWindow(RS.PoeClass, RS.PoeCaption)))
                    {
                        try
                        {
                            var hookStruct = (MSLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                            IntPtr root = Native.GetAncestor(Native.WindowFromPoint(hookStruct.pt), GA_ROOT);
                            // 드롭다운 목록·툴팁은 시세 창과 별개의 최상위 창이라 hwnd 비교만으로는 게임 클릭으로 오인한다.
                            // 우리 창은 모두 같은 UI 스레드에서 만들어지므로 스레드로 구분한다.
                            bool isOwnWindow = Native.GetWindowThreadProcessId(root, IntPtr.Zero)
                                               == Native.GetWindowThreadProcessId(OwnerHwnd, IntPtr.Zero);
                            if (!isOwnWindow)
                                GameClicked(null, EventArgs.Empty);
                        }
                        catch { }
                    }
                }
                WinMain.mMouseHookCallbackTime = DateTime.Now;
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private const int VK_CONTROL = 0x11;
        private const uint GA_ROOT = 2;

        public class MouseEventArgs : EventArgs
        {
            public int zDelta { get; set; }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public System.Drawing.Point pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private enum MouseMessages
        {
            WM_MOUSEWHEEL = 0x020A,
            WM_LBUTTONDOWN = 0x0201,
        }
    }
}