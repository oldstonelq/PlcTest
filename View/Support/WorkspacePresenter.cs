using PlcTest.Models;
using PlcTest.Services;
using PlcTest.View.Controls;
using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PlcTest.View.Support
{
    /// <summary>只在 UI 线程管理手动操作的忙碌态；监视读取不占用按钮，通讯层负责事务互斥。</summary>
    internal sealed class WorkspacePresenter
    {
        private readonly WorkspaceService _service;
        private readonly AddressInputPanel _panel;
        private readonly TextBox _output;
        private readonly TextBox _input;
        private readonly Action<string> _log;
        private readonly Action _refresh;

        internal bool IsBusy { get; private set; }
        internal bool CanOperate => !IsBusy && _panel.IsValid && _service.IsReady;
        internal event Action Written;

        internal WorkspacePresenter(WorkspaceService service, AddressInputPanel panel, TextBox output,
            TextBox input, Action<string> log, Action refresh)
        {
            _service = service;
            _panel = panel;
            _output = output;
            _input = input;
            _log = log;
            _refresh = refresh;
        }

        internal MonitorReadResult ReadForMonitor(PlcAddress address)
        {
            var result = _service.Read(address);
            if (!result.IsSuccess) return MonitorReadResult.Fail(result.ErrorMsg);
            return address.IsBit ? MonitorReadResult.OfBits(result.Data.Bits) : MonitorReadResult.OfWords(result.Data.Words);
        }

        internal void OnReadClick(object sender, EventArgs e) => Run(false);
        internal void OnWriteClick(object sender, EventArgs e) => Run(true);

        private async void Run(bool write)
        {
            if (!CanOperate) return;
            var start = _panel.Address;
            var address = new PlcAddress(start.Area, start.Address, start.IsBit, start.DbNumber, start.Length);
            string input = _input.Text;
            IsBusy = true;
            _refresh();
            try
            {
                if (!write)
                {
                    var result = await Task.Run(() => _service.Read(address));
                    if (_panel.IsDisposed) return;
                    _output.Text = result.IsSuccess ? Describe(address, result.Data) : "读取失败：" + result.ErrorMsg;
                    if (!result.IsSuccess) _log(_output.Text);
                    return;
                }

                var written = await Task.Run(() => _service.Write(address, input));
                if (_panel.IsDisposed) return;
                if (written.IsSuccess)
                {
                    _log((_service.IsLocal ? "模拟值已写入：" : "写入成功：") + AddressTextParser.Format(address) + " × " + written.Data);
                    Written?.Invoke();
                    return;
                }
                string message = DescribeFailure(written);
                _log(message);
                MessageBox.Show(message, written.Kind == ErrorKind.Validation ? "写入值有误" : "提示");
            }
            catch (Exception ex)
            {
                if (_panel.IsDisposed) return;
                if (write) MessageBox.Show("写入异常：" + ex.Message, "提示");
                else _output.Text = "读取异常：" + ex.Message;
            }
            finally
            {
                IsBusy = false;
                if (!_panel.IsDisposed) _refresh();
            }
        }

        internal static string DescribeFailure(Result<int> result)
        {
            string prefix = result.Outcome == WriteOutcome.Unknown ? "写入结果未知，请先核对设备值，勿直接重试："
                : result.Outcome == WriteOutcome.Rejected ? "设备拒绝写入："
                : result.Outcome == WriteOutcome.NotSent ? "未发送：" : "写入失败：";
            string progress = result.CompletedPoints > 0 ? $"（已确认 {result.CompletedPoints} 点）" : string.Empty;
            return prefix + result.ErrorMsg + progress;
        }

        private static string Describe(PlcAddress address, WorkspaceValues data)
        {
            var builder = new StringBuilder(AddressTextParser.Format(address) + " 起 ");
            if (data.Bits != null)
            {
                builder.AppendLine(data.Bits.Length + " 点（按位）");
                int on = 0;
                for (int i = 0; i < data.Bits.Length; i++)
                {
                    builder.Append(data.Bits[i] ? '1' : '0').Append(i % 8 == 7 ? "  " : " ");
                    if (data.Bits[i]) on++;
                }
                return builder.AppendLine().AppendLine().Append($"共 {data.Bits.Length} 点，其中 {on} 点为 1").ToString();
            }
            builder.AppendLine($"{address.Length} 点（{data.Words.Length} 字）");
            var hex = new StringBuilder();
            for (int i = 0; i < data.Words.Length; i++)
            {
                if (i > 0) builder.Append(i % 16 == 0 ? "  " : ", ");
                builder.Append(data.Words[i]);
                hex.Append(((ushort)data.Words[i]).ToString("X4")).Append(i % 16 == 15 ? "  " : " ");
            }
            return builder.AppendLine().AppendLine().AppendLine("HEX: " + hex.ToString().TrimEnd()).ToString();
        }
    }
}
