using PlcTest.Client.ClientProtocolManagement.Melsec;
using PlcTest.Client.PlcClient;
using PlcTest.Models;
using PlcTest.Server.PlcServer.Melsec;
using PlcTest.Server.ServerProtocolManagement.Melsec;
using PlcTest.View.Controls;
using PlcTest.View.Forms;
using PlcTest.View.Support;
using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PlcTest.SmokeTest
{
    internal static partial class Program
    {
        private sealed class DelayedServer : MelsecPlcServer
        {
            internal Action BeforeRead { get; set; }
            internal DelayedServer(LoopbackServerCommunication wire) : base(wire, new MelsecMc3EBinaryServerProtocol()) { }

            public override Result<short[]> ReadWordArray(PlcAddress address)
            {
                BeforeRead?.Invoke();
                return base.ReadWordArray(address);
            }
        }

        private static T Field<T>(object owner, string name) => (T)owner.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

        private static bool PumpUntil(Func<bool> ready)
        {
            var watch = Stopwatch.StartNew();
            while (!ready() && watch.ElapsedMilliseconds < 4000)
            {
                Application.DoEvents();
                Thread.Sleep(1);
            }
            return ready();
        }

        private static void TestWorkspaceOperations()
        {
            Exception error = null;
            var thread = new Thread(() =>
            {
                var wire = new LoopbackServerCommunication();
                var server = new DelayedServer(wire);
                var link = new SessionLink(wire);
                var client = new CommunicationPlcClient(link, new MelsecMc3EBinaryClientProtocol());
                try
                {
                    server.OpenServer();
                    link.ConnectServer();
                    using (var form = new PlcWorkspaceForm(client, ProtocolType.MelsecMc3EBinary))
                        CheckBusy(form, "客户端", wait => link.BeforeReply = wait);
                    using (var form = new PlcServerWorkspaceForm(server, ProtocolType.MelsecMc3EBinary))
                        CheckBusy(form, "服务端", wait => server.BeforeRead = wait);
                    var capability = ProtocolCapability.FromClient(client, ProtocolType.MelsecMc3EBinary);
                    CheckStaleRead(capability, true);
                    CheckStaleRead(capability, false);
                }
                catch (Exception ex) { error = ex; }
                finally { client.Disconnect(); server.CloseServer(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) Check("工作台时序测试执行异常", false, error.ToString());
        }

        private static void CheckBusy(Form form, string name, Action<Action> setDelay)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new System.Drawing.Point(-3000, -3000);
            form.ShowInTaskbar = false;
            form.Show();
            Field<TabControl>(form, "_tabs").SelectedTab = Field<TabPage>(form, "_pageSingle");
            var input = Field<AddressInputPanel>(form, "_addressPanel");
            input.SetAddress("D100");
            var read = Field<Button>(form, "_btnRead");
            var write = Field<Button>(form, "_btnWrite");
            using (var started = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                setDelay(() => { started.Set(); if (!release.Wait(7000)) throw new TimeoutException(); });
                int ticks = 0;
                bool stayedBusy = true;
                Field<System.Windows.Forms.Timer>(form, "_statusTimer").Tick += (s, e) =>
                {
                    if (!started.IsSet || release.IsSet) return;
                    ticks++;
                    stayedBusy &= !read.Enabled && !write.Enabled;
                };
                try
                {
                    read.PerformClick();
                    bool delayed = PumpUntil(() => ticks >= 2);
                    input.SetAddress("D101");
                    Check(name + "：读操作跨两次状态刷新及地址更改仍禁止重入",
                        delayed && stayedBusy && !read.Enabled && !write.Enabled, "tick=" + ticks);
                }
                finally { release.Set(); setDelay(null); }
                var output = Field<Control>(form, "_tbReadResult");
                Check(name + "：完成后恢复按钮，结果属于原地址", PumpUntil(() =>
                    read.Enabled && write.Enabled && output.Text.Contains("D100")), output.Text);
            }
        }

        private static void CheckStaleRead(ProtocolCapability capability, bool replace)
        {
            using (var grid = new MonitorGrid { Capability = capability })
            using (var started = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                grid.CreateControl();
                grid.AddRow("D10", AddressValueKind.Word, 1);
                int updates = 0;
                grid.RowUpdated += (i, result) => updates++;
                grid.Reader = address =>
                {
                    started.Set();
                    if (!release.Wait(6000)) throw new TimeoutException();
                    return MonitorReadResult.OfWords(new[] { (short)address.Address });
                };
                if (replace) grid.ToggleAutoRefresh();
                grid.PollAsync();
                bool pending = started.Wait(3000);
                var rows = Field<DataGridView>(grid, "_grid").Rows;
                if (replace)
                {
                    grid.ToggleAutoRefresh();
                    rows.RemoveAt(0);
                    grid.AddRow("D20", AddressValueKind.Word, 1);
                }
                else rows[0].Cells[MonitorGrid.AddressColumn].Value = "D20";
                release.Set();
                bool done = PumpUntil(() => !Field<bool>(grid, "_polling"));
                string value = grid.GetCellText(0, MonitorGrid.ValueColumn);
                Check((replace ? "暂停后删除并重建行" : "手动刷新时修改地址") + "：旧值不能进入新行及详情页",
                    pending && done && updates == 0 && string.IsNullOrEmpty(value), "值=" + value + " 事件=" + updates);
                grid.PollAsync();
                Check("新一轮仍能正常回填 D20", PumpUntil(() => !Field<bool>(grid, "_polling"))
                    && grid.GetCellText(0, MonitorGrid.ValueColumn) == "20", grid.GetCellText(0, MonitorGrid.StatusColumn));
            }
        }
    }
}
