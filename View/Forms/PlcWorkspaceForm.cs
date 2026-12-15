using PlcTest.Client.ClientInterface;
using PlcTest.Protocols;
using PlcTest.Services;
using PlcTest.Models;
using PlcTest.View.Support;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace PlcTest.View.Forms
{
    /// <summary>
    /// 客户端调试工作台：一个连接一个窗口，地址为主输入、监视列表为常用视图。
    /// <para>
    /// 取代了原来那个「区域 + 起始 + 长度」的单段连续读窗体：现在是「多地址监视 + 单次读写 + 报文」，
    /// 从 MainForm 的 Function 区进入。
    /// </para>
    /// <para>
    /// 协议差异一律通过 <see cref="ProtocolCapability"/> 获取，本窗体里不出现任何厂商判断：
    /// 左侧软元件列表来自能力快照，地址解析与位/字校验由 <see cref="AddressTextParser"/> 负责。
    /// </para>
    /// </summary>
    public partial class PlcWorkspaceForm : Form
    {
        /// <summary>客户端实例</summary>
        private IPlcClient _client;
        private WorkspacePresenter _workspace;
        /// <summary>协议能力快照</summary>
        private ProtocolCapability _capability;
        /// <summary>当前生效的协议私有选项的显示文本（如「机型=Easy · 字节序=CDAB」），空串表示无选项</summary>
        private string _optionText;

        /// <summary>上一次自动填进地址框的软元件（切换列表项时才改，避免每次刷新都覆盖用户输入）</summary>
        private MemoryArea? _lastAreaPicked;

        /// <summary>
        /// 设计器专用构造：只建控件树，不碰数据。Visual Studio 用无参构造实例化窗体，
        /// 所以这里不能做任何依赖 IPlcClient 的事，否则设计器一打开就抛。
        /// </summary>
        public PlcWorkspaceForm()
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
        /// 构造工作区。
        /// </summary>
        /// <param name="client">已连接的客户端</param>
        /// <param name="protocol">当前协议</param>
        /// <param name="endpoint">连接参数，仅用于标题</param>
        /// <param name="options">连接时使用的协议私有选项，仅用于在状态条上显示，可传 null</param>
        public PlcWorkspaceForm(IPlcClient client, ProtocolType protocol, string endpoint = null,
            ProtocolOptions options = null)
            : this()
        {
            InitializeRuntime(client, protocol, endpoint, options);
        }

        /// <summary>
        /// 运行期初始化：绑数据、挂事件、起状态定时器。与控件树（Designer）分开，
        /// 这样设计器只看到结构与属性，不会被真实客户端数据干扰。
        /// </summary>
        private void InitializeRuntime(IPlcClient client, ProtocolType protocol, string endpoint, ProtocolOptions options)
        {
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime)
            {
                // DesignMode 在构造函数里恒为 false，只能用 LicenseManager 判断
                return;
            }

            if (client == null)
            {
                throw new ArgumentNullException("client");
            }

            // 设计尺寸按 1280×820 画；小屏装不下时等比缩小（固定尺寸窗体不会自己适应）
            ClientSize = ScreenFit.Fit(ClientSize);

            _client = client;
            _capability = ProtocolCapability.FromClient(client, protocol);
            _optionText = (options ?? new ProtocolOptions()).Describe(ProtocolOptionCatalog.ForClient(protocol));

            Text = "PLC 工作台 - " + protocol.GetDisplayName()
                + (string.IsNullOrEmpty(endpoint) ? string.Empty : " · " + endpoint);

            FillAreaList();
            _leftTitle.Text = "  软元件（" + _capability.Areas.Count + " 项）";
            _addressPanel.Capability = _capability;
            _monitor.Capability = _capability;
            _workspace = new WorkspacePresenter(new WorkspaceService(client), _addressPanel, _tbReadResult,
                _tbWriteValue, _frameLog.Append, RefreshButtons);
            _monitor.Reader = _workspace.ReadForMonitor;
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

            _lstAreas.SelectedIndexChanged += (s, e) => OnAreaPicked();
            _addressPanel.AddressChanged += (s, e) => RefreshButtons();
            _btnRead.Click += _workspace.OnReadClick;
            _btnClearResult.Click += (s, e) => _tbReadResult.Clear();
            _btnWrite.Click += _workspace.OnWriteClick;

            _client.FrameLogged += _frameLog.Append;

            _statusTimer.Tick += (s, e) => RefreshStatus();
            _statusTimer.Start();

            if (_capability.Areas.Count > 0)
            {
                _lstAreas.SelectedIndex = 0;
            }
            RefreshStatus();
            RefreshButtons();
        }

        #region 左侧软元件

        /// <summary>按协议能力填充左侧软元件列表。</summary>
        private void FillAreaList()
        {
            foreach (DeviceAreaInfo info in _capability.Areas)
            {
                // 用全角空格补齐：中文字宽是西文两倍，用 string.Format 的字符数补位会参差不齐
                string access = info.SupportsBit && info.SupportsWord ? "位字"
                    : info.SupportsBit ? "位\u3000" : "\u3000字";
                _lstAreas.Items.Add(string.Format("{0,-4} {1} {2}", info.Area, access, info.Name));
            }
        }

        /// <summary>
        /// 选中软元件后，把地址框换成该区的 0 号点（只在真的换了区域时才覆盖，避免打断输入）。
        /// </summary>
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

        #endregion

        #region 状态

        /// <summary>刷新底部状态栏：端点、协议、选项摘要、耗时等。</summary>
        private void RefreshStatus()
        {
            bool connected = _client.IsConnected;
            _labStatus.Text = _capability.DisplayName
                + (connected ? " · 已连接" : " · 未连接")
                + " · 软元件 " + _capability.Areas.Count + " 项"
                + (string.IsNullOrEmpty(_optionText) ? string.Empty : " · " + _optionText);
            _labStatus.ForeColor = connected ? Color.FromArgb(15, 110, 86) : Color.FromArgb(163, 45, 45);
            RefreshButtons();
        }

        /// <summary>按连接状态与忙碌状态刷新按钮可用性。</summary>
        private void RefreshButtons()
        {
            bool ready = _workspace.CanOperate;
            _btnRead.Enabled = _btnWrite.Enabled = ready;
            Cursor = _workspace.IsBusy ? Cursors.WaitCursor : Cursors.Default;
        }

        #endregion

        /// <summary>
        /// 释放：同样要退订事件、停表。Close() 会走 OnFormClosing，但 Designers/using 直接 Dispose 时不会，
        /// 少了这一层，定时器会在已销毁的控件上继续 Tick。
        /// </summary>
        /// <summary>
        /// 释放运行期资源：退订帧事件、停状态定时器。
        /// 由 Designer 的 Dispose 调用——Designer 已经声明了 Dispose(bool)，
        /// 这里再用 override 会重复定义，所以改成独立方法。
        /// </summary>
        private void ReleaseRuntime()
        {
            if (_client != null)
            {
                try { _client.FrameLogged -= _frameLog.Append; } catch { }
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
        /// 关窗：退订帧事件并停掉状态定时器，否则窗体释放后协议线程仍会回调。
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            ReleaseRuntime();
            base.OnFormClosing(e);
        }
    }
}
