using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.ServerInterface;
using PlcTest.Services;
using PlcTest.View.Controls;
using PlcTest.View.Support;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PlcTest.View.Forms
{
    /// <summary>
    /// 服务端调试工作台：维护模拟寄存器、直接改写模拟值、看报文。
    /// <para>
    /// 取代了原来那张 21 列的 16 位表格（只能看一段连续区域）。这里与客户端工作台共用
    /// 「地址 / 方式 / 长度」视图和报文控件，两边看到的东西一致，联调时不用在两套表格之间换算。
    /// </para>
    /// <para>
    /// 三种「清」的区别在界面上要能分清（这是之前的界面踩过的坑）：
    /// <list type="bullet">
    /// <item><b>清零区间 / 全部清零</b>：只把值置 0，<b>地址保留</b>，客户端仍能读到；</item>
    /// <item>移除记录或仅取消登记取决于模拟器的实际能力，均不改变访问权限。</item>
    /// </list>
    /// </para>
    /// </summary>
    public partial class PlcServerWorkspaceForm : Form
    {
        /// <summary>服务端实例</summary>
        private IPlcServer _server;
        private RegisterService _registers;
        /// <summary>协议能力快照</summary>
        private ProtocolCapability _capability;
        /// <summary>当前生效的协议私有选项的显示文本，空串表示该协议没有可配项</summary>
        private string _optionText;

        /// <summary>上次从左侧列表选中的软元件区域</summary>
        private MemoryArea? _lastAreaPicked;

        /// <summary>
        /// 设计器专用构造：只建控件树。Visual Studio 用无参构造实例化窗体，
        /// 所以这里不能碰 IPlcServer，否则设计器一打开就抛。
        /// </summary>
        public PlcServerWorkspaceForm()
        {
            InitializeComponent();

            // SplitterDistance 要等控件有真实尺寸才能设，设计器里不执行 Load
            Load += (s, e) =>
            {
                try { _middle.SplitterDistance = 190; } catch { }
                AppTheme.Apply(this);
            };
        }

        /// <summary>
        /// 构造服务端工作台。
        /// </summary>
        /// <param name="server">已启动（或至少已创建）的模拟服务端</param>
        /// <param name="protocol">当前协议</param>
        /// <param name="endpoint">监听地址，仅用于标题</param>
        /// <param name="options">启动时使用的协议私有选项，仅用于状态条显示，可传 null</param>
        public PlcServerWorkspaceForm(IPlcServer server, ProtocolType protocol, string endpoint = null,
            ProtocolOptions options = null)
            : this()
        {
            InitializeRuntime(server, protocol, endpoint, options);
        }

        /// <summary>
        /// 运行期初始化：绑数据、挂事件、起状态定时器。控件树在 Designer 里。
        /// </summary>
        private void InitializeRuntime(IPlcServer server, ProtocolType protocol, string endpoint, ProtocolOptions options)
        {
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
            {
                // DesignMode 在构造函数里恒为 false，只能用 LicenseManager 判断
                return;
            }

            if (server == null)
            {
                throw new ArgumentNullException("server");
            }

            // 设计尺寸按 1280×820 画；小屏装不下时等比缩小（固定尺寸窗体不会自己适应）
            ClientSize = ScreenFit.Fit(ClientSize);

            _server = server;
            _registers = new RegisterService(server);
            _capability = ProtocolCapability.FromServer(server, protocol);
            _optionText = (options ?? new ProtocolOptions()).Describe(ProtocolOptionCatalog.ForServer(protocol));

            Text = "PLC 服务端工作台 - " + protocol.GetDisplayName()
                + (string.IsNullOrEmpty(endpoint) ? string.Empty : " · " + endpoint);

            FillAreaList();
            _leftTitle.Text = "  软元件（" + _capability.Areas.Count + " 项）";
            _addressPanel.Capability = _capability;
            _monitor.Capability = _capability;
            _monitor.Reader = ReadForMonitor;
            _monitor.RowUpdated += _detail.Apply;
            _monitor.AutoRefreshChanged += running =>
            {
                if (!running)
                {
                    _detail.ClearValues();
                }
            };
            _monitor.RowActivated += OnRowActivated;

            // 切到详情页时才重建：平时不必为看不见的控件维护布局
            _pageDetail.Enter += (s, e) => BeginInvoke((Action)(() =>
            {
                // 等这一轮布局结束再重建：Enter 触发时 _flow 的 ClientSize 可能还是旧值
                _detail.Rebuild(_monitor.Items);
            }));

            _detail.Rebuild(_monitor.Items);

            _btnInit.Text = "登记区间";
            _btnRemoveArea.Text = _registers.Registry?.RemovesValues == true ? "删除记录" : "取消登记";
            _registerHint.Text = _registers.Registry == null ? "固定内存，无需登记" : _registers.Registry.RemovesValues
                ? "删除记录也会删除值，清零保留记录" : "取消登记不清零，整区清零包含未登记内存";

            _lstAreas.SelectedIndexChanged += (s, e) => OnAreaPicked();
            _addressPanel.AddressChanged += (s, e) => RefreshButtons();

            _btnInit.Click += (s, e) => InitializeRange();
            _btnResetRange.Click += (s, e) => ResetRange();
            _btnResetAll.Click += (s, e) => ResetAll();
            _btnRemoveArea.Click += (s, e) => RemoveArea();
            _btnRandom.Click += (s, e) => FillRandom();
            _btnRead.Click += OnReadClick;
            _btnClearResult.Click += (s, e) => _tbReadResult.Clear();
            _btnWrite.Click += OnWriteClick;

            _server.FrameLogged += _frameLog.Append;

            _statusTimer.Tick += (s, e) => RefreshStatus();
            _statusTimer.Start();

            if (_capability.Areas.Count > 0)
            {
                _lstAreas.SelectedIndex = 0;
            }
            RefreshStatus();
            RefreshButtons();
        }

        #region 软元件列表

        /// <summary>按协议能力填充左侧软元件列表。</summary>
        private void FillAreaList()
        {
            foreach (DeviceAreaInfo info in _capability.Areas)
            {
                // 全角空格补齐：中文字宽是西文两倍，按字符数补位会参差不齐
                string access = info.SupportsBit && info.SupportsWord ? "位字"
                    : info.SupportsBit ? "位\u3000" : "\u3000字";
                _lstAreas.Items.Add(string.Format("{0,-4} {1} {2}", info.Area, access, info.Name));
            }
        }

        /// <summary>左侧列表选中某个软元件后，把建议地址填进地址栏。</summary>
        private void OnAreaPicked()
        {
            if (_lstAreas.SelectedIndex < 0 || _lstAreas.SelectedIndex >= _capability.Areas.Count)
            {
                return;
            }

            DeviceAreaInfo info = _capability.Areas[_lstAreas.SelectedIndex];
            if (_lastAreaPicked.HasValue && info.Area == _lastAreaPicked.Value)
            {
                return;
            }
            _lastAreaPicked = info.Area;

            AddressValueKind kind = info.SupportsBit ? AddressValueKind.Bit : AddressValueKind.Word;
            _addressPanel.Kind = kind;
            _addressPanel.SetAddress(info.Area.ToString() + "0");
            _monitor.SuggestAddress(info.Area.ToString() + "0", kind);
        }

        #endregion

        #region 寄存器操作

        private void InitializeRange()
        {
            if (!RequireRegisters(out PlcAddress address) || _registers.Registry == null) return;
            var result = _registers.Register(address);
            _frameLog.Append(result.IsSuccess ? $"{AddressTextParser.Format(address)} 起新增登记 {result.Data} 项" : result.ErrorMsg);
            _monitor.PollOnce();
        }

        private void ResetRange()
        {
            if (!RequireRegisters(out PlcAddress address) || _registers.Initializer == null) return;
            _registers.Initializer.ResetRegisterValues(address, address.Length);
            _frameLog.Append($"{AddressTextParser.Format(address)} 起 {address.Length} 点已清零（登记保留）");
            _monitor.PollOnce();
        }

        private void ResetAll()
        {
            if (!RequireRegisters(out PlcAddress address) || _registers.Initializer == null) return;
            _registers.Initializer.ResetAllRegisterValues(address.Area);
            _frameLog.Append(address.Area + " 区域全部内存已清零（登记保留）");
            _monitor.PollOnce();
        }

        private void RemoveArea()
        {
            if (!RequireRegisters(out PlcAddress address) || _registers.Registry == null) return;
            string effect = _registers.Registry.RemovesValues
                ? "删除全部记录和值，未写入前读回默认值" : "取消全部登记，保留内存值";
            string message = address.Area + " 区域：" + effect;
            if (MessageBox.Show(message + "。要继续吗？", _btnRemoveArea.Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            _registers.Registry.RemoveAllRegisters(address.Area);
            _frameLog.Append(message);
            _monitor.PollOnce();
        }

        private void FillRandom()
        {
            if (!RequireRegisters(out PlcAddress address)) return;
            var result = _registers.FillRandom(address);
            _frameLog.Append(result.IsSuccess
                ? $"{AddressTextParser.Format(address)} 起已填充 {result.Data}/{address.Length} 点" : result.ErrorMsg);
            _monitor.PollOnce();
        }

        private bool RequireRegisters(out PlcAddress address)
        {
            address = _addressPanel.Address;
            string error = _addressPanel.IsValid ? _registers.Validate(address) : _addressPanel.ErrorMessage ?? "请先输入地址";
            if (error == null) return true;
            MessageBox.Show("地址不可用：" + error, "提示");
            return false;
        }

        #endregion

        #region 读取 / 写入

        /// <summary>
        /// 双击监视表的某行：重建详情页并定位过去。
        /// 先重建再切页——<c>ScrollControlIntoView</c> 对不可见的控件不起作用。
        /// </summary>
        /// <param name="index">条目序号</param>
        private void OnRowActivated(int index)
        {
            _tabs.SelectedTab = _pageDetail;

            // 切页之后再排一帧：这时候 TabPage 才有真实尺寸，
            // Rebuild 才能算出正确的块宽，ScrollControlIntoView 也才滚得动。
            BeginInvoke((Action)(() =>
            {
                _detail.Rebuild(_monitor.Items);
                _detail.FocusRegion(index);
            }));
        }

        /// <summary>监视表 / 详情页的读取入口：按地址与长度从模拟内存取值。</summary>
        private MonitorReadResult ReadForMonitor(PlcAddress address)
        {
            if (!_server.ServerIsOpen)
            {
                return MonitorReadResult.Fail("服务未启动");
            }

            if (address.IsBit)
            {
                Result<bool[]> bits = _server.ReadBitArray(address);
                return bits.IsSuccess ? MonitorReadResult.OfBits(bits.Data) : MonitorReadResult.Fail(bits.ErrorMsg);
            }

            Result<short[]> words = _server.ReadWordArray(address);
            return words.IsSuccess ? MonitorReadResult.OfWords(words.Data) : MonitorReadResult.Fail(words.ErrorMsg);
        }

        /// <summary>「读取」按钮：读一次并显示结果。</summary>
        private async void OnReadClick(object sender, EventArgs e)
        {
            if (!_addressPanel.IsValid)
            {
                _tbReadResult.Text = "地址不可用：" + (_addressPanel.ErrorMessage ?? "请先输入地址");
                return;
            }

            PlcAddress address = _addressPanel.Address;
            address.Length = _addressPanel.Length;

            SetBusy(true);
            try
            {
                if (address.IsBit)
                {
                    Result<bool[]> result = await Task.Run(() => _server.ReadBitArray(address));
                    _tbReadResult.Text = result.IsSuccess
                        ? DescribeBits(address, result.Data)
                        : "读取失败：" + result.ErrorMsg;
                }
                else
                {
                    Result<short[]> result = await Task.Run(() => _server.ReadWordArray(address));
                    _tbReadResult.Text = result.IsSuccess
                        ? DescribeWords(address, result.Data)
                        : "读取失败：" + result.ErrorMsg;
                }
            }
            catch (Exception ex)
            {
                _tbReadResult.Text = "读取异常：" + ex.Message;
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>「写入」按钮：写一次并显示结果。</summary>
        private async void OnWriteClick(object sender, EventArgs e)
        {
            if (!_addressPanel.IsValid)
            {
                MessageBox.Show("地址不可用：" + (_addressPanel.ErrorMessage ?? "请先输入地址"), "提示");
                return;
            }

            PlcAddress address = _addressPanel.Address;
            string text = _tbWriteValue.Text;

            SetBusy(true);
            try
            {
                if (address.IsBit)
                {
                    bool[] values;
                    string error;
                    if (!TryParseBits(text, out values, out error))
                    {
                        MessageBox.Show(error, "写入值有误");
                        return;
                    }

                    address = AddressLayout.For(_server).ForWrite(address, values.Length);
                    Result<bool> result = values.Length == 1
                        ? await Task.Run(() => _server.WriteBit(address, values[0]))
                        : await Task.Run(() => _server.WriteBitArray(address, values));

                    ShowWriteResult(result, address, address.Length);
                }
                else
                {
                    short[] values;
                    string error;
                    if (!TryParseWords(text, out values, out error))
                    {
                        MessageBox.Show(error, "写入值有误");
                        return;
                    }

                    address = AddressLayout.For(_server).ForWrite(address, values.Length);
                    Result<bool> result = values.Length == 1
                        ? await Task.Run(() => _server.WriteWord(address, values[0]))
                        : await Task.Run(() => _server.WriteWordArray(address, values));

                    ShowWriteResult(result, address, address.Length);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("写入异常：" + ex.Message, "提示");
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>把写入结果写到结果框，失败时标红。</summary>
        private void ShowWriteResult(Result<bool> result, PlcAddress address, int count)
        {
            if (result.IsSuccess)
            {
                _frameLog.Append("模拟值已写入：" + AddressTextParser.Format(address) + " × " + count);
                _monitor.PollOnce();
                return;
            }

            MessageBox.Show("写入失败：" + result.ErrorMsg, "提示");
        }

        /// <summary>把用户输入解析成位数组，失败时带出原因。</summary>
        private static bool TryParseBits(string text, out bool[] values, out string error)
        {
            values = null;
            error = null;

            string[] parts = SplitValues(text);
            if (parts.Length == 0)
            {
                error = "请输入写入值，例如 1 或 1,0,1";
                return false;
            }

            values = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i];
                if (token == "1" || string.Equals(token, "true", StringComparison.OrdinalIgnoreCase))
                {
                    values[i] = true;
                }
                else if (token == "0" || string.Equals(token, "false", StringComparison.OrdinalIgnoreCase))
                {
                    values[i] = false;
                }
                else
                {
                    error = "第 " + (i + 1) + " 个值不是 0/1：" + token;
                    return false;
                }
            }
            return true;
        }

        /// <summary>把用户输入解析成字数组，失败时带出原因。</summary>
        private static bool TryParseWords(string text, out short[] values, out string error)
        {
            values = null;
            error = null;

            string[] parts = SplitValues(text);
            if (parts.Length == 0)
            {
                error = "请输入写入值，例如 100 或 100,200";
                return false;
            }

            values = new short[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i];
                long value;
                bool ok = token.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? long.TryParse(token.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out value)
                    : long.TryParse(token, out value);

                if (!ok || value < short.MinValue || value > ushort.MaxValue)
                {
                    error = "第 " + (i + 1) + " 个值超出 16 位范围：" + token;
                    return false;
                }

                values[i] = unchecked((short)value);
            }
            return true;
        }

        /// <summary>按逗号 / 空格 / 分号把一串数值拆成若干段。</summary>
        private static string[] SplitValues(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new string[0];
            }

            return text.Split(new char[] { ' ', ',', '\t', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>位数组转成可显示的 0/1 串。</summary>
        private static string DescribeBits(PlcAddress address, bool[] values)
        {
            if (values == null || values.Length == 0)
            {
                return "没有数据";
            }

            var builder = new StringBuilder();
            builder.AppendLine(AddressTextParser.Format(address) + " 起 " + values.Length + " 点（按位）");

            int on = 0;
            for (int i = 0; i < values.Length; i++)
            {
                builder.Append(values[i] ? "1" : "0");
                builder.Append(i % 8 == 7 ? "  " : " ");
                if (values[i]) { on++; }
            }

            builder.AppendLine();
            builder.AppendLine();
            builder.Append("共 " + values.Length + " 点，其中 " + on + " 点为 1");
            return builder.ToString();
        }

        /// <summary>字数组转成逗号分隔的十进制串。</summary>
        private static string DescribeWords(PlcAddress address, short[] values)
        {
            if (values == null || values.Length == 0)
            {
                return "没有数据";
            }

            var builder = new StringBuilder();
            builder.AppendLine(AddressTextParser.Format(address) + " 起 " + values.Length + " 字（按字）");

            var hex = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                builder.Append(values[i]);
                builder.Append(i % 16 == 15 ? "  " : ", ");
                hex.Append(((ushort)values[i]).ToString("X4"));
                hex.Append(i % 16 == 15 ? "  " : " ");
            }

            builder.AppendLine();
            builder.AppendLine();
            builder.AppendLine("HEX: " + hex.ToString().TrimEnd());
            return builder.ToString();
        }

        #endregion

        #region 状态

        /// <summary>刷新底部状态栏：连接方式、选项摘要、耗时等。</summary>
        private void RefreshStatus()
        {
            bool running = _server.ServerIsOpen;
            _labStatus.Text = _capability.DisplayName
                + (running ? " · 运行中" : " · 已停止")
                + " · 客户端 " + _server.ClientCount
                + " · 软元件 " + _capability.Areas.Count + " 项"
                + (string.IsNullOrEmpty(_optionText) ? string.Empty : " · " + _optionText);
            _labStatus.ForeColor = running ? Color.FromArgb(15, 110, 86) : Color.FromArgb(163, 45, 45);
            RefreshButtons();
        }

        /// <summary>按连接状态与忙碌状态刷新按钮可用性。</summary>
        private void RefreshButtons()
        {
            bool ready = _server.ServerIsOpen && _addressPanel.IsValid;
            _btnRead.Enabled = _btnWrite.Enabled = ready;
            _btnInit.Enabled = _btnRemoveArea.Enabled = ready && _registers.Registry != null;
            _btnResetRange.Enabled = _btnResetAll.Enabled = ready && _registers.Initializer != null;
            _btnRandom.Enabled = ready;
        }

        /// <summary>切换忙碌态：读写期间禁用按钮，避免重入。</summary>
        private void SetBusy(bool busy)
        {
            if (busy)
            {
                _btnRead.Enabled = false;
                _btnWrite.Enabled = false;
                Cursor = Cursors.WaitCursor;
            }
            else
            {
                RefreshButtons();
                Cursor = Cursors.Default;
            }
        }

        #endregion

        /// <summary>
        /// 释放运行期资源：退订帧事件、停状态定时器。
        /// 由 Designer 的 Dispose 调用——Designer 已经声明了 Dispose(bool)，这里再 override 会重复定义。
        /// </summary>
        private void ReleaseRuntime()
        {
            if (_server != null)
            {
                try { _server.FrameLogged -= _frameLog.Append; } catch { }
            }

            try
            {
                if (_statusTimer != null)
                {
                    _statusTimer.Stop();
                }
            }
            catch
            {
                // 停表失败不影响关闭
            }
        }

        /// <summary>
        /// 关窗：与 Dispose 相同的清理，走 Close() 路径时执行。
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            ReleaseRuntime();
            base.OnFormClosing(e);
        }
    }
}
