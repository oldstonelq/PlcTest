using PlcTest.Models;
using PlcTest.View.Support;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PlcTest.View.Controls
{
    /// <summary>
    /// 监视列表：一行一个地址，按固定周期轮询，值与状态就地刷新。
    /// <para>
    /// 为什么不再用「区域 + 起始 + 长度 + 21 列固定表」：那种表只能看一段连续区域，
    /// 且列是按 16 位字画的，位地址与字地址混不进同一屏。联调时真正想看的是
    /// 「M100 通没通、D100 现在多少、DB1 有没有超时」——不同区域、不同位/字，一张表解决。
    /// </para>
    /// <para>
    /// 读取在主线程之外执行：单次读写超时 1 秒，同步调用会把界面卡住；
    /// 但写回控件必须在 UI 线程，所以是「后台读 → BeginInvoke 写」。
    /// <see cref="PollOnce"/> 是同步版本，只用于本地模拟内存和测试。
    /// </para>
    /// </summary>
    public partial class MonitorGrid : UserControl
    {
        private const int ColAddress = 0;
        private const int ColKind = 1;
        private const int ColLength = 2;
        private const int ColValue = 3;
        private const int ColStatus = 4;

        /// <summary>正在读（防止上一次没读完又发起一轮）</summary>
        private bool _polling;

        // 仅 UI 线程递增。行号只在同一版本内有效，暂停或编辑后不得复用旧快照。
        private volatile int _revision;

        /// <summary>下次点「添加」时的建议地址（由宿主的软元件列表决定）</summary>
        private string _lastSuggested = "M0";

        /// <summary>建议地址对应的位/字方式</summary>
        private AddressValueKind _suggestedKind = AddressValueKind.Bit;

        /// <summary>
        /// 某一行读完后触发，参数是行号与结果。
        /// 详情页靠它拿数据——它自己不发起读取，否则同一批地址要读两遍。
        /// </summary>
        public event Action<int, MonitorReadResult> RowUpdated;

        /// <summary>
        /// 双击某一行（表头不算）。宿主据此切到详情页并定位到对应区块。
        /// </summary>
        public event Action<int> RowActivated;

        /// <summary>
        /// 自动刷新开/关变化。宿主据此在停止后清掉详情页的旧读数——
        /// 不再更新的数字留在屏幕上比空着更容易误判。
        /// </summary>
        public event Action<bool> AutoRefreshChanged;

        /// <summary>地址解析与读取的实现，由宿主窗体提供（客户端或服务端）</summary>
        public Func<PlcAddress, MonitorReadResult> Reader { get; set; }

        /// <summary>当前协议能力，用于解析地址文本</summary>
        public ProtocolCapability Capability { get; set; }

        /// <summary>轮询周期（毫秒）</summary>
        public int Period
        {
            get
            {
                int period;
                return int.TryParse(_tbPeriod.Text, out period) && period >= 50 ? period : 500;
            }
        }

        /// <summary>是否正在自动刷新</summary>
        public bool IsAutoRefresh
        {
            get { return _timer.Enabled; }
        }

        /// <summary>表格当前是否只读（自动刷新期间为 true）</summary>
        public bool IsGridReadOnly
        {
            get { return _grid.ReadOnly; }
        }

        /// <summary>
        /// 构造：控件树（工具栏、表格、五个列、轮询定时器）都在 Designer 里，
        /// 这里只绑事件与默认值。
        /// </summary>
        public MonitorGrid()
        {
            InitializeComponent();

            Capability = ProtocolCapability.Empty;

            _btnAdd.Click += (s, e) => AddRow(_lastSuggested, _suggestedKind, 1);
            _btnRemove.Click += (s, e) => RemoveSelectedRows();
            _btnRefresh.Click += (s, e) => PollAsync();
            _btnPause.Click += (s, e) => ToggleAutoRefresh();

            _tbPeriod.TextChanged += (s, e) => _timer.Interval = Period;

            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex != ColValue && e.ColumnIndex != ColStatus)
                {
                    _revision++;
                    _grid.Rows[e.RowIndex].Cells[ColValue].Value = string.Empty;
                    ValidateRow(e.RowIndex);
                }
            };

            _grid.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0)
                {
                    return;
                }

                Action<int> handler = RowActivated;
                if (handler != null)
                {
                    handler(e.RowIndex);
                }
            };

            _timer.Tick += (s, e) => PollAsync();

            // 用户按 Delete 键删行也要跟着刷新按钮状态
            _grid.RowsAdded += (s, e) => _revision++;
            _grid.RowsRemoved += (s, e) => { _revision++; UpdateButtonState(); };
            _grid.Sorted += (s, e) => _revision++;

            UpdateButtonState();
        }

        /// <summary>
        /// 建议一个地址，之后点「添加」就用它（例如左侧列表选中 M 区时传 "M0"）。
        /// </summary>
        public void SuggestAddress(string addressText, AddressValueKind kind)
        {
            _lastSuggested = string.IsNullOrEmpty(addressText) ? _lastSuggested : addressText;
            _suggestedKind = kind;
        }

        /// <summary>
        /// 追加一行。
        /// </summary>
        public void AddRow(string addressText, AddressValueKind kind, int length)
        {
            int index = _grid.Rows.Add(
                addressText ?? string.Empty,
                kind == AddressValueKind.Word ? "字" : "位",
                length < 1 ? 1 : length,
                string.Empty,
                string.Empty);

            SetStatus(index, string.IsNullOrEmpty(addressText) ? "待填地址" : "待刷新", false);
            _grid.CurrentCell = _grid.Rows[index].Cells[ColAddress];
            UpdateButtonState();
        }

        /// <summary>
        /// 删除选中的行（从后往前删，避免索引漂移）。
        /// </summary>
        public void RemoveSelectedRows()
        {
            var indexes = new List<int>();
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                indexes.Add(row.Index);
            }
            indexes.Sort();
            for (int i = indexes.Count - 1; i >= 0; i--)
            {
                _grid.Rows.RemoveAt(indexes[i]);
            }

            UpdateButtonState();
        }

        /// <summary>当前行数（测试与宿主统计用）</summary>
        public int RowCount
        {
            get { return _grid.Rows.Count; }
        }

        /// <summary>
        /// 当前所有监视条目，按表格行序。
        /// 每次访问从单元格现读，不单独缓存：地址/方式/长度随时可改，
        /// 缓存一份就要同时处理行增删、单元格编辑、Delete 键删行三条同步路径，不值当。
        /// </summary>
        public IReadOnlyList<MonitorItem> Items
        {
            get
            {
                var items = new List<MonitorItem>(_grid.Rows.Count);
                for (int i = 0; i < _grid.Rows.Count; i++)
                {
                    items.Add(ReadItem(i));
                }
                return items;
            }
        }

        /// <summary>读某一行的单元格文本（测试与宿主用）</summary>
        public string GetCellText(int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= _grid.Rows.Count
                || columnIndex < 0 || columnIndex >= _grid.Columns.Count)
            {
                return null;
            }
            return Convert.ToString(_grid.Rows[rowIndex].Cells[columnIndex].Value);
        }

        /// <summary>地址列</summary>
        public const int AddressColumn = ColAddress;
        /// <summary>方式列</summary>
        public const int KindColumn = ColKind;
        /// <summary>长度列</summary>
        public const int LengthColumn = ColLength;
        /// <summary>值列</summary>
        public const int ValueColumn = ColValue;
        /// <summary>状态列</summary>
        public const int StatusColumn = ColStatus;

        /// <summary>开启 / 停止自动刷新</summary>
        public void ToggleAutoRefresh()
        {
            SetAutoRefresh(!_timer.Enabled);
        }

        /// <summary>
        /// 开/关自动刷新。表格空着时不允许开——空轮询没有意义。
        /// </summary>
        private void SetAutoRefresh(bool running)
        {
            if (running && _grid.Rows.Count == 0)
            {
                return;
            }

            if (_timer.Enabled == running)
            {
                return;
            }

            _revision++;
            _timer.Enabled = running;
            _btnPause.Text = running ? "暂停" : "开始";

            UpdateButtonState();

            Action<bool> handler = AutoRefreshChanged;
            if (handler != null)
            {
                handler(running);
            }
        }

        /// <summary>
        /// 没有行时，刷新、删除、开始都没有意义，一律置灰；
        /// 若此时还在自动刷新（比如刚把最后一行删掉），顺手停掉。
        /// </summary>
        private void UpdateButtonState()
        {
            bool hasRows = _grid.Rows.Count > 0;
            bool running = _timer.Enabled;

            // 防呆：开始刷新后监视集合就不该再变——表格转只读，加/删按钮置灰。
            // 只读不影响选中与双击，跳详情页的路径仍然通。
            // 边刷边改会让表格行与详情页区块错位，读到的是「改之前那一行」的值。
            _grid.ReadOnly = running;
            _btnAdd.Enabled = !running;
            _btnRemove.Enabled = hasRows && !running;
            _btnRefresh.Enabled = hasRows;
            _btnPause.Enabled = hasRows;

            if (!hasRows && running)
            {
                SetAutoRefresh(false);
            }
        }

        /// <summary>
        /// 同步刷新本地模拟值，并使尚未回填的旧轮次失效。远程刷新走 <see cref="PollAsync"/>。
        /// </summary>
        public void PollOnce()
        {
            if (IsDisposed || Reader == null)
            {
                return;
            }

            int revision = ++_revision;
            for (int i = 0; i < _grid.Rows.Count && revision == _revision; i++)
            {
                var result = ReadRow(i);
                if (revision == _revision) ApplyOne(i, result);
            }
        }

        /// <summary>
        /// 后台读一轮，回 UI 线程写。上一轮没结束时直接跳过，避免超时叠加把线程池占满。
        /// </summary>
        public void PollAsync()
        {
            if (IsDisposed || Reader == null || _polling)
            {
                return;
            }

            // 后台只接触地址快照和读取委托，不访问控件或切换到新连接。
            int revision = _revision;
            var reader = Reader;
            var capability = Capability;
            var jobs = new List<KeyValuePair<int, PlcAddress>>();
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                PlcAddress address;
                string error;
                if (TryResolveRow(i, out address, out error))
                {
                    jobs.Add(new KeyValuePair<int, PlcAddress>(i, address));
                }
                else if (error != null)
                {
                    SetStatus(i, error, true);
                }
            }

            if (jobs.Count == 0)
            {
                return;
            }

            _polling = true;
            Task.Run(() =>
            {
                var results = new List<KeyValuePair<int, MonitorReadResult>>(jobs.Count);
                foreach (var job in jobs)
                {
                    if (revision != _revision) break;
                    results.Add(new KeyValuePair<int, MonitorReadResult>(job.Key, Read(reader, job.Value)));
                }

                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        try
                        {
                            foreach (var item in results)
                            {
                                if (IsDisposed || revision != _revision || Reader != reader || Capability != capability) break;
                                ApplyOne(item.Key, item.Value);
                            }
                        }
                        finally { _polling = false; }
                    }));
                }
                catch (ObjectDisposedException) { _polling = false; }
                catch (InvalidOperationException) { _polling = false; }
            });
        }

        /// <summary>
        /// 读一行（同步），供 <see cref="PollOnce"/> 使用。
        /// </summary>
        private MonitorReadResult ReadRow(int rowIndex)
        {
            PlcAddress address;
            string error;
            if (!TryResolveRow(rowIndex, out address, out error))
            {
                return MonitorReadResult.Fail(error);
            }
            return Read(Reader, address);
        }

        /// <summary>调一次读取委托，异常在这里兜住，统一转成失败结果。</summary>
        private static MonitorReadResult Read(Func<PlcAddress, MonitorReadResult> reader, PlcAddress address)
        {
            try
            {
                return reader == null ? MonitorReadResult.Fail("未连接") : reader(address);
            }
            catch (Exception ex)
            {
                return MonitorReadResult.Fail(ex.Message);
            }
        }

        /// <summary>
        /// 读出一行的条目信息。不校验地址是否合法——非法时
        /// <see cref="MonitorItem.Address"/> 为 null，详情页照样给它留一块并显示原因。
        /// </summary>
        private MonitorItem ReadItem(int rowIndex)
        {
            DataGridViewRow row = _grid.Rows[rowIndex];
            string text = Convert.ToString(row.Cells[ColAddress].Value);
            AddressValueKind kind = Convert.ToString(row.Cells[ColKind].Value) == "字"
                ? AddressValueKind.Word
                : AddressValueKind.Bit;

            int length;
            if (!int.TryParse(Convert.ToString(row.Cells[ColLength].Value), out length) || length < 1)
            {
                length = 1;
            }

            Result<PlcAddress> parsed = AddressTextParser.Parse(text, Capability, kind);
            return new MonitorItem(text, kind, length, parsed.IsSuccess ? parsed.Data : null);
        }

        /// <summary>
        /// 把一行的文本解析成地址；解析失败返回 false 并带出原因。
        /// <paramref name="error"/> 为 null 表示这一行是空的（不算错，跳过）。
        /// </summary>
        private bool TryResolveRow(int rowIndex, out PlcAddress address, out string error)
        {
            address = null;
            error = null;

            DataGridViewRow row = _grid.Rows[rowIndex];
            string text = Convert.ToString(row.Cells[ColAddress].Value);
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                return false;
            }

            AddressValueKind kind = Convert.ToString(row.Cells[ColKind].Value) == "字"
                ? AddressValueKind.Word
                : AddressValueKind.Bit;

            int length;
            if (!int.TryParse(Convert.ToString(row.Cells[ColLength].Value), out length) || length < 1)
            {
                length = 1;
            }

            Result<PlcAddress> parsed = AddressTextParser.Parse(text, Capability, kind);
            if (!parsed.IsSuccess)
            {
                error = parsed.ErrorMsg;
                return false;
            }

            parsed.Data.Length = length;
            address = parsed.Data;
            return true;
        }

        /// <summary>
        /// 把一次读取结果写回表格。
        /// </summary>
        private void ApplyOne(int rowIndex, MonitorReadResult result)
        {
            if (rowIndex < 0 || rowIndex >= _grid.Rows.Count)
            {
                return;
            }

            if (result == null)
            {
                SetStatus(rowIndex, "无结果", true);
            }
            else if (!result.Success)
            {
                SetStatus(rowIndex, result.Error, true);
            }
            else
            {
                _grid.Rows[rowIndex].Cells[ColValue].Value = Describe(result);
                SetStatus(rowIndex, "OK", false);
            }

            // 详情页订阅这里。result 可能为 null（无结果），由订阅方决定怎么显示。
            Action<int, MonitorReadResult> handler = RowUpdated;
            if (handler != null)
            {
                handler(rowIndex, result);
            }
        }

        /// <summary>
        /// 值的显示：位用紧凑的 0/1 串（不加空格，同样宽度能多放一倍）、字用十进制。
        /// 超过 16 个只显示前 16 个，但末尾必须带上真实总数——
        /// 只写一个省略号的话，长度 20 和长度 16 看起来一模一样。
        /// </summary>
        private static string Describe(MonitorReadResult result)
        {
            const int limit = 16;

            if (result.Bits != null)
            {
                int count = Math.Min(result.Bits.Length, limit);
                var chars = new char[count];
                for (int i = 0; i < count; i++)
                {
                    chars[i] = result.Bits[i] ? '1' : '0';
                }
                string text = new string(chars);
                return result.Bits.Length > limit
                    ? text + " … (" + result.Bits.Length + ")"
                    : text;
            }

            if (result.Words != null)
            {
                int count = Math.Min(result.Words.Length, limit);
                var parts = new List<string>(count);
                for (int i = 0; i < count; i++)
                {
                    parts.Add(result.Words[i].ToString());
                }
                string text = string.Join(", ", parts);
                return result.Words.Length > limit
                    ? text + " … (" + result.Words.Length + ")"
                    : text;
            }

            return string.Empty;
        }

        /// <summary>
        /// 地址/方式/长度被改写后立刻校验一次，把错误提前暴露在「状态」列，不必等到下一轮。
        /// </summary>
        private void ValidateRow(int rowIndex)
        {
            PlcAddress address;
            string error;
            if (TryResolveRow(rowIndex, out address, out error))
            {
                SetStatus(rowIndex, "待刷新", false);
            }
            else
            {
                SetStatus(rowIndex, error ?? "待填地址", error != null);
            }
        }

        /// <summary>写状态列，并按成败着色。</summary>
        private void SetStatus(int rowIndex, string text, bool isError)
        {
            if (rowIndex < 0 || rowIndex >= _grid.Rows.Count)
            {
                return;
            }

            DataGridViewCell cell = _grid.Rows[rowIndex].Cells[ColStatus];
            cell.Value = text;
            cell.Style.ForeColor = isError ? AppTheme.Danger : AppTheme.Success;
        }
    }
}
