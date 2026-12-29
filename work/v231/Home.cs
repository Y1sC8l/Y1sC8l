using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace OfflineKit
{
    public sealed class ToolHome : Grid
    {
        public sealed class Group
        {
            public string name { get; set; }
            public string color { get; set; }
            public string bg { get; set; }
            public Tool[] tools { get; set; }
        }

        public sealed class Tool
        {
            public string id { get; set; }
            public string name { get; set; }
            public string desc { get; set; }
            public string keywords { get; set; }
            public string path { get; set; }
        }

        sealed class Card
        {
            public Button Button;
            public Border Icon;
            public TextBlock Name, Description;
            public string Index;
            public int Column, Row;
        }

        const string Ink = "#162B37", Muted = "#5D6F7F", Green = "#087963", Line = "#DFE6EB";
        readonly Action<string> open;
        readonly List<Card> cards = new List<Card>();
        readonly Grid header = new Grid(), body = new Grid(), board = new Grid(), categories = new Grid();
        readonly TextBlock title = Label("全部工具", 25, Ink, true), total = Label("16", 14, Muted, true);
        readonly TextBox search = new TextBox();
        readonly Border box = new Border(), slash = new Border();
        readonly TextBlock placeholder = Label("搜索工具或功能", 14, "#758694");
        readonly StackPanel empty = new StackPanel();
        readonly Button clear;
        readonly ControlTemplate plain = ButtonTemplate(7, false);
        readonly ControlTemplate tileStyle = ButtonTemplate(13, true);
        List<Card> results;
        bool filtering;
        int gap;
        double sectionHeight;

        public bool SearchFocused { get { return search.IsKeyboardFocusWithin; } }
        public void FocusSearch() { search.Focus(); search.SelectAll(); }
        public void Reset() { search.Clear(); if (IsVisible) Focus(); }

        public ToolHome(Action<string> open)
        {
            this.open = open;
            Focusable = true;
            Background = Paint("#F4F7F9");
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            // Inherit the application's offline Chinese fallback font on Windows Server.
            Rows(this, 68, -1);
            header.MaxWidth = body.MaxWidth = 1260;
            header.VerticalAlignment = VerticalAlignment.Center;
            Add(this, new Border { Background = Brushes.White, BorderBrush = Paint(Line),
                BorderThickness = new Thickness(0, 0, 0, 1), Child = header });
            BuildHeader();

            body.MaxHeight = 784;
            body.VerticalAlignment = VerticalAlignment.Stretch;
            Rows(body, 88, 40, -1, 60);
            Add(this, body, 1);
            var banner = new Grid();
            var left = Stack(title, new Border { Child = total, Padding = new Thickness(9, 3, 9, 3),
                CornerRadius = new CornerRadius(7), Background = Paint("#E6ECF1"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 1, 0, 0) });
            left.HorizontalAlignment = HorizontalAlignment.Left;
            Add(banner, left);
            clear = PlainButton("清空搜索", Glyph("M6 6L18 18M18 6L6 18", Muted, 16, 2), FocusAndClear);
            BuildSearch();
            Add(banner, box);
            Add(body, banner);
            Add(body, categories, 1);
            Add(body, board, 2);
            Rows(board, -1, -1, -1, -1);
            Group[] groups;
            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.json"))
            using (var reader = new StreamReader(file, Encoding.UTF8))
                groups = new JavaScriptSerializer().Deserialize<Group[]>(reader.ReadToEnd());
            for (int i = 0; i < groups.Length; i++) AddGroup(groups[i], i);
            BuildEmpty();
            BuildFooter();
            SizeChanged += delegate { ArrangeHome(); };
            PreviewKeyDown += OnHomeKey;
            search.TextChanged += delegate { Filter(); };
            IsVisibleChanged += delegate { if (!IsVisible && search.Text.Length != 0) search.Clear(); };
            Filter();
        }

        void BuildHeader()
        {
            var logo = new Border { Width = 38, Height = 38, Background = Paint(Green),
                CornerRadius = new CornerRadius(11),
                Child = Glyph("M8 7V5Q8 3.5 9.5 3.5H14.5Q16 3.5 16 5V7 M4.5 7H19.5Q21.5 7 21.5 9V18Q21.5 20 19.5 20H4.5Q2.5 20 2.5 18V9Q2.5 7 4.5 7Z M2.5 12H10M14 12H21.5M10 11H14V14H10Z", "White", 25) };
            var name = Label("工具包离线版", 20, Ink, true);
            name.Margin = new Thickness(11, 0, 9, 0);
            var version = new Border { Background = Paint("#E4F3EE"), Padding = new Thickness(7, 2, 7, 2),
                CornerRadius = new CornerRadius(6), Child = Label("4.0", 12, Green, true),
                VerticalAlignment = VerticalAlignment.Center };
            var brand = PlainButton("工具包离线版 4.0", Stack(logo, name, version), Reset);
            brand.HorizontalAlignment = HorizontalAlignment.Left;
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.ToolTip = "返回全部工具";
            Add(header, brand);
            var shield = Glyph("M12 2L21 5.5V11Q21 18 12 22Q3 18 3 11V5.5Z M8.5 12L11 14.5L16 9", Green, 18);
            var privacy = Label("仅在本机处理", 13, Muted);
            privacy.Margin = new Thickness(6, 0, 17, 0);
            var rule = new Border { Width = 1, Height = 16, Background = Paint("#D8E2E7"), Margin = new Thickness(0, 0, 8, 0) };
            var hint = Glyph("M12 2A10 10 0 1 1 12 22A10 10 0 1 1 12 2 M9 9A3 3 0 1 1 13.5 11.6Q12 12.5 12 14 M12 17V17.3", "#405867", 17);
            var helpText = Label("使用说明", 13, "#405867");
            helpText.Margin = new Thickness(6, 0, 0, 0);
            var help = PlainButton("使用说明", Stack(hint, helpText), delegate { open("about"); });
            help.Tag = "about";
            help.Padding = new Thickness(9, 5, 9, 5);
            help.Margin = new Thickness(0, 0, -9, 0);
            var right = Stack(shield, privacy, rule, help);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            Add(header, right);
        }

        void BuildSearch()
        {
            box.HorizontalAlignment = HorizontalAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Background = Brushes.White;
            box.BorderBrush = Paint("#D4DFE5");
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(10);
            box.Height = 40;
            box.Padding = new Thickness(12, 0, 7, 0);
            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            Add(inner, Glyph("M10.5 3A7.5 7.5 0 1 1 10.5 18A7.5 7.5 0 1 1 10.5 3 M16 16L21 21", Muted, 18, 1.9));
            placeholder.Margin = new Thickness(10, 0, 0, 0);
            placeholder.IsHitTestVisible = false;
            Add(inner, placeholder, 0, 1);
            search.FontSize = 14;
            search.MaxLength = 80;
            search.BorderThickness = new Thickness(0);
            search.Background = Brushes.Transparent;
            search.Margin = new Thickness(8, 2, 4, 2);
            search.Foreground = Paint(Ink);
            search.CaretBrush = Paint(Green);
            search.VerticalContentAlignment = VerticalAlignment.Center;
            search.FocusVisualStyle = null;
            search.TabIndex = 0;
            search.GotKeyboardFocus += delegate { box.BorderBrush = Paint(Green); };
            search.LostKeyboardFocus += delegate { box.BorderBrush = Paint("#D4DFE5"); };
            AutomationProperties.SetName(search, "搜索工具或功能");
            AutomationProperties.SetAutomationId(search, "SearchTools");
            Add(inner, search, 0, 1);
            slash.Width = 22;
            slash.Height = 22;
            slash.Background = Paint("#F6F8FA");
            slash.CornerRadius = new CornerRadius(5);
            slash.BorderThickness = new Thickness(1);
            slash.BorderBrush = Paint(Line);
            slash.Child = Label("/", 12, Muted);
            ((TextBlock)slash.Child).TextAlignment = TextAlignment.Center;
            Add(inner, slash, 0, 2);
            clear.Width = clear.Height = 26;
            clear.ToolTip = "清空搜索（Esc）";
            Add(inner, clear, 0, 2);
            box.Child = inner;
            box.MouseLeftButtonDown += delegate { if (!SearchFocused) search.Focus(); };
        }

        void AddGroup(Group group, int column)
        {
            categories.ColumnDefinitions.Add(new ColumnDefinition());
            board.ColumnDefinitions.Add(new ColumnDefinition());
            var marker = new Border { Background = Paint(group.color), CornerRadius = new CornerRadius(2),
                Width = 4, Height = 16, Margin = new Thickness(0, 0, 9, 0) };
            var heading = PlainButton(group.name, Stack(marker, Label(group.name, 15, "#344858", true)),
                delegate { search.Text = group.name; FocusSearch(); });
            heading.ToolTip = "仅查看" + group.name;
            heading.Padding = new Thickness(0, 1, 0, 1);
            heading.VerticalAlignment = VerticalAlignment.Center;
            var groupHeader = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            groupHeader.Children.Add(heading);
            groupHeader.Children.Add(new Border { Height = 1, Background = Paint(Line),
                Margin = new Thickness(12, 0, 0, 0) });
            Add(categories, groupHeader, 0, column);
            for (int row = 0; row < group.tools.Length; row++)
            {
                Tool tool = group.tools[row];
                var card = new Card { Column = column, Row = row,
                    Index = Normalize(group.name + tool.name + tool.desc + tool.keywords + tool.id),
                    Name = Label(tool.name, 16, Ink, true), Description = Label(tool.desc, 13, Muted) };
                card.Icon = new Border { Background = Paint(group.bg), CornerRadius = new CornerRadius(11),
                    Child = Glyph(tool.path, group.color, 23), VerticalAlignment = VerticalAlignment.Center };
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(card.Name);
                texts.Children.Add(card.Description);
                var content = new DockPanel { VerticalAlignment = VerticalAlignment.Center, LastChildFill = true };
                content.Children.Add(card.Icon);
                content.Children.Add(texts);
                var tile = new Button { Style = null, Template = tileStyle, Background = Brushes.White,
                    BorderBrush = Paint(Line), Content = content, Cursor = Cursors.Hand,
                    FocusVisualStyle = null, Tag = tool.id };
                tile.Resources["CardColor"] = Paint(group.color);
                tile.Click += delegate { open(tool.id); };
                AutomationProperties.SetName(tile, tool.name);
                AutomationProperties.SetHelpText(tile, tool.desc);
                AutomationProperties.SetAutomationId(tile, tool.id);
                card.Button = tile;
                cards.Add(card);
                Add(board, tile, row, column);
            }
        }

        void BuildEmpty()
        {
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            empty.Children.Add(Glyph("M10.5 3A7.5 7.5 0 1 1 10.5 18A7.5 7.5 0 1 1 10.5 3 M16 16L21 21 M7.5 10.5H13.5", "#8698A5", 36, 1.6));
            var msg = Label("没有找到匹配的工具", 16, Ink, true);
            msg.Margin = new Thickness(0, 12, 0, 6);
            empty.Children.Add(msg);
            var reset = PlainButton("查看全部工具", Label("查看全部工具", 14, Green), FocusAndClear);
            reset.HorizontalAlignment = HorizontalAlignment.Center;
            reset.Padding = new Thickness(12, 6, 12, 6);
            reset.Background = Brushes.White;
            reset.BorderBrush = Paint("#C2DED7");
            empty.Children.Add(reset);
            Add(body, empty, 2);
        }

        void BuildFooter()
        {
            var footer = new Grid();
            var pic = Glyph("M4.5 3.5H19.5Q21 3.5 21 5V19Q21 20.5 19.5 20.5H4.5Q3 20.5 3 19V5Q3 3.5 4.5 3.5Z M3 17L8 12L12 16L16.5 10.5L21 15 M8 7A1 1 0 1 0 8 9A1 1 0 1 0 8 7", Muted, 16);
            var tip = Label("拖入图片或按", 13, Muted);
            tip.Margin = new Thickness(6, 0, 0, 0);
            var left = Stack(pic, tip, Keycap("Ctrl"), Label("+", 12, Muted), Keycap("V"), Label("粘贴，即可识别表格", 13, Muted));
            left.HorizontalAlignment = HorizontalAlignment.Left;
            var right = Label("请核对识别结果中的金额、日期和编号", 13, Muted);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            Add(footer, left);
            Add(footer, right);
            Add(body, footer, 3);
        }

        static Border Keycap(string name)
        {
            return new Border { Background = Brushes.White, CornerRadius = new CornerRadius(5),
                BorderBrush = Paint("#D7E1E8"), BorderThickness = new Thickness(1), Padding = new Thickness(6, 1, 6, 2),
                Margin = new Thickness(5, 0, 5, 0), Child = Label(name, 12, Muted) };
        }

        void ArrangeHome()
        {
            bool narrow = ActualWidth < 1040, small = ActualWidth < 970;
            bool compact = ActualHeight < 620;
            int margin = small ? 16 : narrow ? 22 : 32;
            gap = small || compact ? 10 : 14;
            header.Margin = body.Margin = new Thickness(margin, 0, margin, 0);
            RowDefinitions[0].Height = new GridLength(compact ? 55 : 68);
            body.RowDefinitions[0].Height = new GridLength(compact ? 63 : 86);
            body.RowDefinitions[3].Height = new GridLength(compact ? 42 : 61);
            sectionHeight = compact ? 31 : 39;
            box.Height = compact ? 37 : 41;
            box.Width = narrow ? 280 : 320;
            title.FontSize = compact ? 22 : 25;
            foreach (var card in cards)
            {
                card.Icon.Width = card.Icon.Height = small ? 34 : narrow || compact ? 38 : 42;
                card.Icon.Margin = new Thickness(0, 0, small ? 9 : narrow ? 10 : 13, 0);
                var glyph = (Viewbox)card.Icon.Child;
                glyph.Width = glyph.Height = small ? 20 : narrow ? 21 : 23;
                card.Name.FontSize = small || compact ? 15 : 16;
                card.Description.FontSize = narrow ? 12 : 13;
                card.Description.Margin = new Thickness(0, compact ? 3 : 5, 0, 0);
                card.Button.Padding = new Thickness(small ? 11 : narrow ? 13 : 17, 0, small ? 5 : 10, 0);
            }
            LayoutCards();
        }

        static string Normalize(string s)
        {
            try { s = s.Normalize(NormalizationForm.FormKC); }
            catch (ArgumentException) { /* A paste may end with an incomplete surrogate pair. */ }
            return Regex.Replace(s.ToLowerInvariant(), @"\s+", "");
        }

        void Filter()
        {
            string key = Normalize(search.Text);
            filtering = key.Length > 0;
            title.Text = filtering ? "搜索结果" : "全部工具";
            results = cards.Where(t => !filtering || t.Index.Contains(key)).ToList();
            total.Text = results.Count.ToString();
            placeholder.Visibility = slash.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility = results.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            categories.Visibility = filtering ? Visibility.Collapsed : Visibility.Visible;
            LayoutCards();
        }

        void LayoutCards()
        {
            if (results == null) return;
            body.RowDefinitions[1].Height = new GridLength(filtering ? 0 : sectionHeight);
            board.Margin = new Thickness(-gap / 2, -gap / 2, -gap / 2, -gap / 2);
            categories.Margin = new Thickness(-gap / 2, -gap / 2, -gap / 2, gap);
            foreach (FrameworkElement label in categories.Children) label.Margin = new Thickness(gap / 2 + 1, 0, gap / 2, 0);
            foreach (var card in cards)
            {
                int index = results.IndexOf(card);
                card.Button.Visibility = index < 0 ? Visibility.Collapsed : Visibility.Visible;
                if (index < 0) continue;
                card.Button.Margin = new Thickness(gap / 2);
                card.Button.TabIndex = 1 + index;
                SetColumn(card.Button, filtering ? index % 4 : card.Column);
                SetRow(card.Button, filtering ? index / 4 : card.Row);
            }
        }

        void FocusAndClear() { search.Clear(); search.Focus(); }

        void OnHomeKey(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) ||
                (!SearchFocused && e.Key == Key.OemQuestion && Keyboard.Modifiers == ModifierKeys.None))
                FocusSearch();
            else if (e.Key == Key.Escape && (SearchFocused || search.Text.Length > 0)) Reset();
            else if (SearchFocused && e.Key == Key.Enter && results.Count > 0)
                open((string)results[0].Button.Tag);
            else if (SearchFocused && e.Key == Key.Down && results.Count > 0) results[0].Button.Focus();
            else return;
            e.Handled = true;
        }

        Button PlainButton(string name, UIElement content, Action action)
        {
            var b = new Button { Style = null, Template = plain, Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand, Content = content, FocusVisualStyle = null };
            b.Resources["CardColor"] = Paint(Green);
            AutomationProperties.SetName(b, name);
            b.Click += delegate { action(); };
            return b;
        }

        static ControlTemplate ButtonTemplate(int radius, bool card)
        {
            const string xaml = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
                <Border x:Name='Frame' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'
                  CornerRadius='RADIUS' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
                    <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Stretch'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Frame' Property='BorderBrush' Value='HOVERBORDER'/>
                        <Setter TargetName='Frame' Property='Background' Value='HOVERBG'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                        <Setter TargetName='Frame' Property='BorderBrush' Value='{DynamicResource CardColor}'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='Frame' Property='Background' Value='#EAF2F5'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml.Replace("RADIUS", radius.ToString())
                .Replace("HOVERBORDER", card ? "{DynamicResource CardColor}" : "Transparent")
                .Replace("HOVERBG", card ? "#FAFDFD" : "#ECF3F5"));
        }

        static Brush Paint(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        static Viewbox Glyph(string d, string color, double side, double stroke = 1.75)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Stroke = Paint(color),
                StrokeThickness = stroke, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round });
            return new Viewbox { Width = side, Height = side, Child = canvas };
        }

        static TextBlock Label(string text, int size, string color, bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Paint(color),
                FontWeight = bold ? FontWeights.DemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }

        static StackPanel Stack(params UIElement[] children)
        {
            var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var child in children) stack.Children.Add(child);
            return stack;
        }

        static void Rows(Grid grid, params int[] heights)
        {
            foreach (int h in heights)
                grid.RowDefinitions.Add(new RowDefinition { Height = h < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(h) });
        }

        static void Add(Grid grid, UIElement item, int row = 0, int column = 0)
        {
            SetRow(item, row);
            SetColumn(item, column);
            grid.Children.Add(item);
        }
    }
}
