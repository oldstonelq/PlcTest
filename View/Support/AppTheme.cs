using System;
using System.Drawing;
using System.Windows.Forms;

namespace PlcTest.View.Support
{
    /// <summary>
    /// 界面外观的统一来源：字体、配色与常见控件的样式。
    /// 窗体在构造末尾调用 <see cref="Apply"/>，运行时创建的控件直接取这里的字段，
    /// 色值只出现在这一处，换主题不必翻遍设计器。
    /// </summary>
    internal static class AppTheme
    {
        /// <summary>
        /// 窗体与容器背景。比纯白略灰，用来衬出卡片和表格的边界。
        /// </summary>
        public static readonly Color WindowBackground = Color.FromArgb(244, 246, 249);

        /// <summary>
        /// 卡片、输入框与表格的底色。
        /// </summary>
        public static readonly Color Surface = Color.White;

        /// <summary>
        /// 边框与分隔线。
        /// </summary>
        public static readonly Color Border = Color.FromArgb(217, 222, 231);

        /// <summary>
        /// 禁用按钮的底板。比 Surface 灰一档，用来和可用状态拉开距离。
        /// </summary>
        public static readonly Color DisabledSurface = Color.FromArgb(244, 245, 247);

        /// <summary>
        /// 禁用按钮的文字。比 TextPrimary 淡得多，配合底板一起表意。
        /// </summary>
        public static readonly Color DisabledText = Color.FromArgb(176, 181, 190);

        /// <summary>
        /// 禁用按钮的边框。比 Border 更淡，弱化轮廓。
        /// </summary>
        public static readonly Color DisabledBorder = Color.FromArgb(233, 236, 241);

        /// <summary>
        /// 主要文字。
        /// </summary>
        public static readonly Color TextPrimary = Color.FromArgb(31, 35, 41);

        /// <summary>
        /// 次要文字：字段说明、状态栏、坐标轴标签。
        /// </summary>
        public static readonly Color TextSecondary = Color.FromArgb(100, 106, 115);

        /// <summary>
        /// 成功 / 正常状态：读到值、连接正常。
        /// </summary>
        public static readonly Color Success = Color.FromArgb(15, 110, 86);

        /// <summary>
        /// 错误 / 失败状态：读取失败、地址非法。
        /// </summary>
        public static readonly Color Danger = Color.FromArgb(163, 45, 45);

        /// <summary>
        /// 信息 / 提示状态：发出的报文、说明性文字。
        /// </summary>
        public static readonly Color Info = Color.FromArgb(24, 95, 165);

        /// <summary>
        /// 强调色，用于主按钮与选中态。
        /// </summary>
        public static readonly Color Accent = Color.FromArgb(22, 119, 255);

        /// <summary>
        /// 强调色的悬停态。
        /// </summary>
        public static readonly Color AccentHover = Color.FromArgb(64, 150, 255);

        /// <summary>
        /// 强调色的按下态。
        /// </summary>
        public static readonly Color AccentPressed = Color.FromArgb(9, 88, 217);

        /// <summary>
        /// 普通按钮的悬停底色。
        /// </summary>
        public static readonly Color ControlHover = Color.FromArgb(240, 246, 255);

        /// <summary>
        /// 普通按钮的按下底色。
        /// </summary>
        public static readonly Color ControlPressed = Color.FromArgb(226, 236, 250);

        /// <summary>
        /// 表头底色。
        /// </summary>
        public static readonly Color GridHeader = Color.FromArgb(250, 251, 252);

        /// <summary>
        /// 表格交替行底色，与表头同色系，避免斑马纹太重。
        /// </summary>
        public static readonly Color GridAlternateRow = Color.FromArgb(250, 251, 252);

        /// <summary>
        /// 表格网格线。
        /// </summary>
        public static readonly Color GridLine = Color.FromArgb(235, 238, 242);

        /// <summary>
        /// 表格选中行底色。
        /// </summary>
        public static readonly Color GridSelection = Color.FromArgb(230, 244, 255);

        /// <summary>
        /// 曲线绘图区底色。比纯白略深一点，没有数据时也能看出「这里是一张图」。
        /// </summary>
        public static readonly Color ChartPlot = Color.FromArgb(249, 250, 252);

        /// <summary>
        /// 曲线配色，通道多于四种时循环取用。色相拉开，黑白打印也能分辨深浅。
        /// </summary>
        public static readonly Color[] SeriesColors =
        {
            Color.FromArgb(22, 119, 255),
            Color.FromArgb(250, 140, 22),
            Color.FromArgb(82, 196, 26),
            Color.FromArgb(245, 34, 45),
            Color.FromArgb(114, 46, 209)
        };

        /// <summary>
        /// 正文与控件文字字体。9 磅微软雅黑与原来的 9 磅宋体视觉大小接近，但小字号下更清晰。
        /// 字体对象随类型存活到进程结束，不实现释放：每帧重建字体既慢又会累积 GDI 句柄。
        /// </summary>
        private static readonly Font s_bodyFont = new Font("Microsoft YaHei", 9F, FontStyle.Regular, GraphicsUnit.Point);

        /// <summary>
        /// 卡片数值字体，比正文大且加粗。
        /// </summary>
        private static readonly Font s_valueFont = new Font("Microsoft YaHei", 13F, FontStyle.Bold, GraphicsUnit.Point);

        /// <summary>
        /// 曲线标题字体。
        /// </summary>
        private static readonly Font s_titleFont = new Font("Microsoft YaHei", 12F, FontStyle.Bold, GraphicsUnit.Point);

        /// <summary>
        /// 正文与控件文字字体。
        /// </summary>
        public static Font BodyFont
        {
            get { return s_bodyFont; }
        }

        /// <summary>
        /// 卡片数值字体。
        /// </summary>
        public static Font ValueFont
        {
            get { return s_valueFont; }
        }

        /// <summary>
        /// 曲线标题字体。
        /// </summary>
        public static Font TitleFont
        {
            get { return s_titleFont; }
        }

        /// <summary>
        /// 把一个窗体及其子控件切换到统一外观。递归处理，窗体只需在构造末尾调用一次。
        /// </summary>
        /// <param name="form">要应用样式的窗体</param>
        public static void Apply(Form form)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            form.SuspendLayout();
            try
            {
                form.BackColor = WindowBackground;
                form.ForeColor = TextPrimary;
                ApplyTo(form);
            }
            finally
            {
                form.ResumeLayout(true);
            }
        }

        /// <summary>
        /// 普通按钮：白底细边，悬停时浅蓝。
        /// </summary>
        /// <param name="button">目标按钮</param>
        public static void StyleButton(Button button)
        {
            if (button == null)
            {
                throw new ArgumentNullException(nameof(button));
            }

            button.FlatStyle = FlatStyle.Flat;
            // 系统视觉样式会盖掉上面设置的颜色，必须同时关掉。
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = ControlHover;
            button.FlatAppearance.MouseDownBackColor = ControlPressed;
            button.Font = BodyFont;
            button.Cursor = Cursors.Hand;

            // 微软雅黑 9pt 的行高比原来的 Microsoft Sans Serif 大约 3px。
            // 项目里多数按钮本来就 24 高，只有监视表和日志工具条那批是 22，
            // 22 装雅黑差一点，文字底部连同下边框一起被裁掉。按字体实际高度兜底，
            // 不去改设计器里的尺寸——别的按钮本来就是够的。
            int minHeight = Math.Max(24, BodyFont.Height + 8);
            if (button.Height < minHeight)
            {
                button.Height = minHeight;
            }

            // 关掉系统视觉样式后，WinForms 不会再画禁用态，只把文字灰度化，
            // 底板和边框维持原样，于是「可用」和「不可用」几乎一样。
            // 这里按状态把三样一起换掉，并挂上事件跟随后续变化——
            // UpdateButtonState 会在运行时反复改 Enabled，只在 Load 时上一次色会停在初始状态。
            ApplyButtonState(button);
            button.EnabledChanged -= OnButtonEnabledChanged;
            button.EnabledChanged += OnButtonEnabledChanged;
        }

        /// <summary>
        /// Enabled 变化后重新上色。
        /// </summary>
        /// <param name="sender">来源按钮</param>
        /// <param name="e">事件参数</param>
        private static void OnButtonEnabledChanged(object sender, EventArgs e)
        {
            Button button = sender as Button;
            if (button != null)
            {
                ApplyButtonState(button);
            }
        }

        /// <summary>
        /// 普通按钮按可用状态上色。
        /// </summary>
        /// <param name="button">目标按钮</param>
        private static void ApplyButtonState(Button button)
        {
            if (button.Enabled)
            {
                button.BackColor = Surface;
                button.ForeColor = TextPrimary;
                button.FlatAppearance.BorderColor = Border;
            }
            else
            {
                button.BackColor = DisabledSurface;
                button.ForeColor = DisabledText;
                button.FlatAppearance.BorderColor = DisabledBorder;
            }
        }

        /// <summary>
        /// 主按钮：强调色实底、白字。一屏只应有一个，用来引导「保存」「开始」这类主操作。
        /// </summary>
        /// <param name="button">目标按钮</param>
        public static void ApplyPrimary(Button button)
        {
            StyleButton(button);

            // StyleButton 挂的是普通配色的事件，这里换成主按钮版本，
            // 否则 Enabled 一变就被改回白底。
            button.EnabledChanged -= OnButtonEnabledChanged;
            button.EnabledChanged -= OnPrimaryEnabledChanged;
            button.EnabledChanged += OnPrimaryEnabledChanged;

            ApplyPrimaryState(button);
        }

        /// <summary>
        /// Enabled 变化后重新给主按钮上色。
        /// </summary>
        /// <param name="sender">来源按钮</param>
        /// <param name="e">事件参数</param>
        private static void OnPrimaryEnabledChanged(object sender, EventArgs e)
        {
            Button button = sender as Button;
            if (button != null)
            {
                ApplyPrimaryState(button);
            }
        }

        /// <summary>
        /// 主按钮按可用状态上色：可用是强调色实底，禁用退成和普通按钮一样的灰。
        /// </summary>
        /// <param name="button">目标按钮</param>
        private static void ApplyPrimaryState(Button button)
        {
            if (button.Enabled)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Accent;
                button.FlatAppearance.MouseOverBackColor = AccentHover;
                button.FlatAppearance.MouseDownBackColor = AccentPressed;
            }
            else
            {
                button.BackColor = DisabledSurface;
                button.ForeColor = DisabledText;
                button.FlatAppearance.BorderColor = DisabledBorder;
                button.FlatAppearance.MouseOverBackColor = DisabledSurface;
                button.FlatAppearance.MouseDownBackColor = DisabledSurface;
            }
        }

        /// <summary>
        /// 记录表的样式：白底、浅灰表头、只保留横向网格线。
        /// </summary>
        /// <param name="grid">目标表格</param>
        public static void StyleGrid(DataGridView grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            // 关掉系统表头绘制，否则下面的表头配色不生效。
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = Surface;
            grid.GridColor = GridLine;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;

            grid.ColumnHeadersDefaultCellStyle.BackColor = GridHeader;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = GridHeader;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.Font = BodyFont;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

            grid.DefaultCellStyle.BackColor = Surface;
            grid.DefaultCellStyle.ForeColor = TextPrimary;
            grid.DefaultCellStyle.SelectionBackColor = GridSelection;
            grid.DefaultCellStyle.SelectionForeColor = TextPrimary;
            grid.DefaultCellStyle.Font = BodyFont;
            grid.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);

            grid.AlternatingRowsDefaultCellStyle.BackColor = GridAlternateRow;
            grid.RowTemplate.Height = 26;
        }

        /// <summary>
        /// 工具条：白底、浅灰分隔线，悬停项浅蓝。
        /// </summary>
        /// <param name="strip">目标工具条</param>
        public static void StyleToolStrip(ToolStrip strip)
        {
            if (strip == null)
            {
                throw new ArgumentNullException(nameof(strip));
            }

            strip.BackColor = Surface;
            strip.ForeColor = TextPrimary;
            strip.Font = BodyFont;
            strip.RenderMode = ToolStripRenderMode.Professional;
            strip.Renderer = new AppToolStripRenderer();

            foreach (ToolStripItem item in strip.Items)
            {
                item.Font = BodyFont;
                // 状态文字用次要色，视觉上退到按钮之后。
                item.ForeColor = item is ToolStripLabel ? TextSecondary : TextPrimary;
            }
        }

        /// <summary>
        /// 分组筛选条：铺在记录表上方的浅灰条。
        /// </summary>
        /// <param name="bar">目标容器</param>
        public static void StyleGroupBar(FlowLayoutPanel bar)
        {
            if (bar == null)
            {
                throw new ArgumentNullException(nameof(bar));
            }

            bar.BackColor = WindowBackground;
        }

        /// <summary>
        /// 分组按钮：外观是切换芯片，选中时浅蓝底、深色字。
        /// </summary>
        /// <param name="button">目标单选按钮</param>
        public static void StyleRadioChip(RadioButton button)
        {
            if (button == null)
            {
                throw new ArgumentNullException(nameof(button));
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Border;
            // 选中态用浅底而不是实心强调色：文字颜色无法随状态切换，实心底会看不清。
            button.FlatAppearance.CheckedBackColor = GridSelection;
            button.FlatAppearance.MouseOverBackColor = ControlHover;
            button.BackColor = Surface;
            button.ForeColor = TextPrimary;
            button.Font = BodyFont;
            button.Cursor = Cursors.Hand;

            // 微软雅黑 9pt 的行高比原来的 Microsoft Sans Serif 大约 3px。
            // 项目里多数按钮本来就 24 高，只有监视表和日志工具条那批是 22，
            // 22 装雅黑差一点，文字底部连同下边框一起被裁掉。按字体实际高度兜底，
            // 不去改设计器里的尺寸——别的按钮本来就是够的。
            int minHeight = Math.Max(24, BodyFont.Height + 8);
            if (button.Height < minHeight)
            {
                button.Height = minHeight;
            }
        }

        /// <summary>
        /// 按控件类型套用样式，并递归处理子控件。容器只改背景，内容控件按类型分别处理。
        /// </summary>
        /// <param name="control">待处理的控件</param>
        private static void ApplyTo(Control control)
        {
            if (control is Button)
            {
                StyleButton((Button)control);
            }
            else if (control is RadioButton)
            {
                StyleRadioChip((RadioButton)control);
            }
            else if (control is RichTextBox)
            {
                StyleRichTextBox((RichTextBox)control);
            }
            else if (control is TextBox)
            {
                StyleTextBox((TextBox)control);
            }
            else if (control is ComboBox)
            {
                StyleComboBox((ComboBox)control);
            }
            else if (control is CheckedListBox)
            {
                StyleCheckedListBox((CheckedListBox)control);
            }
            else if (control is ListBox)
            {
                StyleListBox((ListBox)control);
            }
            else if (control is Label)
            {
                StyleLabel((Label)control);
            }
            else if (control is DataGridView)
            {
                StyleGrid((DataGridView)control);
            }
            else if (control is ToolStrip)
            {
                StyleToolStrip((ToolStrip)control);
            }
            else if (control is FlowLayoutPanel)
            {
                StyleGroupBar((FlowLayoutPanel)control);
            }
            else if (control is TabPage)
            {
                control.BackColor = Surface;
                control.Font = BodyFont;
            }
            else if (control is TabControl)
            {
                control.Font = BodyFont;
            }
            else if (control is Panel || control is SplitContainer || control is UserControl)
            {
                control.BackColor = WindowBackground;
            }

            // 表格与工具条内部不是普通子控件，递归进去只会改到滚动条，没有意义。
            if (control.Controls.Count > 0 && !(control is DataGridView) && !(control is ToolStrip))
            {
                foreach (Control child in control.Controls)
                {
                    ApplyTo(child);
                }
            }
        }

        /// <summary>
        /// 输入框：白底、细边框。
        /// </summary>
        /// <param name="textBox">目标输入框</param>
        private static void StyleTextBox(TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
            textBox.BackColor = Surface;
            textBox.ForeColor = TextPrimary;
            textBox.Font = BodyFont;
        }

        /// <summary>
        /// 下拉框：扁平样式，与输入框同底色。
        /// </summary>
        /// <param name="comboBox">目标下拉框</param>
        private static void StyleComboBox(ComboBox comboBox)
        {
            comboBox.FlatStyle = FlatStyle.Flat;
            comboBox.BackColor = Surface;
            comboBox.ForeColor = TextPrimary;
            comboBox.Font = BodyFont;
        }

        /// <summary>
        /// 勾选列表：白底细边框，用于回放窗体的通道选择。
        /// </summary>
        /// <param name="listBox">目标列表</param>
        private static void StyleCheckedListBox(CheckedListBox listBox)
        {
            listBox.BorderStyle = BorderStyle.FixedSingle;
            listBox.BackColor = Surface;
            listBox.ForeColor = TextPrimary;
            listBox.Font = BodyFont;
        }

        /// <summary>
        /// 日志区：白底深字。字体不在这里定——日志通常要等宽字体，由控件自己决定。
        /// </summary>
        /// <param name="box">目标富文本框</param>
        private static void StyleRichTextBox(RichTextBox box)
        {
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Surface;
            box.ForeColor = TextPrimary;
        }

        /// <summary>
        /// 列表：白底细边框，用于左侧软元件列表。
        /// </summary>
        /// <param name="listBox">目标列表</param>
        private static void StyleListBox(ListBox listBox)
        {
            listBox.BorderStyle = BorderStyle.FixedSingle;
            listBox.BackColor = Surface;
            listBox.ForeColor = TextPrimary;
            listBox.Font = BodyFont;
        }

        /// <summary>
        /// 标签：只换字体；原先显式设成 GrayText 的保留「次要」语义，换成主题的次要色。
        /// </summary>
        /// <param name="label">目标标签</param>
        private static void StyleLabel(Label label)
        {
            label.Font = BodyFont;
            if (label.ForeColor == SystemColors.GrayText)
            {
                label.ForeColor = TextSecondary;
            }
        }

        /// <summary>
        /// 工具条的配色表。默认配色是带渐变的浅灰，与白底界面不搭，这里全部改成平色。
        /// </summary>
        private sealed class AppToolStripRenderer : ToolStripProfessionalRenderer
        {
            /// <summary>
            /// 用自定义配色初始化渲染器。
            /// </summary>
            public AppToolStripRenderer()
                : base(new AppToolStripColorTable())
            {
            }
        }

        /// <summary>
        /// 工具条与下拉菜单的配色表。
        /// </summary>
        private sealed class AppToolStripColorTable : ProfessionalColorTable
        {
            /// <inheritdoc />
            public override Color ToolStripGradientBegin
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ToolStripGradientMiddle
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ToolStripGradientEnd
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ToolStripBorder
            {
                get { return Border; }
            }

            /// <inheritdoc />
            public override Color ToolStripDropDownBackground
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ImageMarginGradientBegin
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ImageMarginGradientMiddle
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ImageMarginGradientEnd
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color ButtonSelectedHighlight
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color ButtonSelectedGradientBegin
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color ButtonSelectedGradientEnd
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color ButtonPressedGradientBegin
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color ButtonPressedGradientMiddle
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color ButtonPressedGradientEnd
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color ButtonCheckedGradientBegin
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color ButtonCheckedGradientMiddle
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color ButtonCheckedGradientEnd
            {
                get { return ControlPressed; }
            }

            /// <inheritdoc />
            public override Color MenuItemSelected
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color MenuItemSelectedGradientBegin
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color MenuItemSelectedGradientEnd
            {
                get { return ControlHover; }
            }

            /// <inheritdoc />
            public override Color SeparatorDark
            {
                get { return Border; }
            }

            /// <inheritdoc />
            public override Color SeparatorLight
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color StatusStripGradientBegin
            {
                get { return Surface; }
            }

            /// <inheritdoc />
            public override Color StatusStripGradientEnd
            {
                get { return Surface; }
            }
        }
    }
}
