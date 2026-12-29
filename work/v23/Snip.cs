using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Forms = System.Windows.Forms;

namespace ShiBiao {
sealed partial class Desktop {
    // Called from the two capture buttons after any running scan has stopped.
    void DirectSnip() {
        if (Working || closing || !Win.IsVisible) return;
        Picture selected = null;
        Exception failure = null;
        try {
            Win.Hide();
            selected = ScreenSelection.Take();
        } catch (Exception ex) {
            failure = ex.GetBaseException();
        } finally {
            if (!closing && !Win.Dispatcher.HasShutdownStarted) {
                Win.Show();
                Win.Activate();
            }
        }
        if (closing || !Win.IsVisible) return;
        if (failure != null) {
            Warn("无法直接截图。可使用 Win + Shift + S 截图，然后回到这里按 Ctrl + V。\n\n" + failure.Message);
        } else if (selected == null) {
            Hint("已取消截图，原来的内容已保留。");
        } else {
            Import(selected, "截图", "");
        }
    }
}

// The temporary picker and the snapshot share the same native pixel coordinates.
// The only image passed back to the application is the selected rectangle.
sealed class ScreenSelection : Forms.Form {
    [DllImport("user32.dll")]
    static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")]
    static extern int DwmFlush();

    static IntPtr EnterPixelMode() {
        try {
            IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
            return old != IntPtr.Zero ? old : SetThreadDpiAwarenessContext(new IntPtr(-3));
        } catch (EntryPointNotFoundException) {
            return IntPtr.Zero;
        }
    }
    internal static Picture Take() {
        // Let Windows finish hiding the caller before freezing the desktop.
        Thread.Sleep(180);
        try { DwmFlush(); } catch (DllNotFoundException) {} catch (EntryPointNotFoundException) {}
        IntPtr old = EnterPixelMode();
        try {
            Rectangle bounds = Forms.SystemInformation.VirtualScreen;
            if (bounds.Width < 8 || bounds.Height < 8 ||
                (long)bounds.Width * bounds.Height > 64000000L)
                throw new InvalidOperationException("当前多屏桌面的像素范围过大或不可用。");
            using (Bitmap snapshot = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb)) {
                using (Graphics copy = Graphics.FromImage(snapshot))
                    copy.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                Rectangle selected;
                using (ScreenSelection picker = new ScreenSelection(snapshot, bounds)) {
                    if (picker.ShowDialog() != Forms.DialogResult.OK) return null;
                    selected = picker.selection;
                }
                return ReadArea(snapshot, selected);
            }
        } finally {
            if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old);
        }
    }

    static Picture ReadArea(Bitmap photo, Rectangle area) {
        // Apply the same size limits as Picture.FromSource, without resampling
        // ordinary snips or copying the whole desktop into a managed array.
        double k = Math.Min(7200.0 / Math.Max(area.Width, area.Height),
                            Math.Sqrt(16000000.0 / ((long)area.Width * area.Height)));
        if (k < 1) {
            int w = Math.Max(8, (int)(area.Width * k));
            int h = Math.Max(8, (int)(area.Height * k));
            Rectangle dst = new Rectangle(0, 0, w, h);
            using (Bitmap reduced = new Bitmap(w, h, PixelFormat.Format32bppRgb)) {
                using (Graphics g = Graphics.FromImage(reduced)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (Bitmap crop = photo.Clone(area, PixelFormat.Format32bppRgb))
                    using (ImageAttributes edge = new ImageAttributes()) {
                        edge.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(crop, dst, 0, 0, crop.Width, crop.Height, GraphicsUnit.Pixel, edge);
                    }
                }
                return CopyPixels(reduced, dst);
            }
        }
        return CopyPixels(photo, area);
    }

    static Picture CopyPixels(Bitmap photo, Rectangle area) {
        int rowBytes = checked(area.Width * 4);
        byte[] pixels = new byte[checked(rowBytes * area.Height)];
        BitmapData bits = photo.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try {
            for (int y = 0; y < area.Height; y++)
                Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, rowBytes * y, rowBytes);
        } finally {
            photo.UnlockBits(bits);
        }
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return new Picture(area.Width, area.Height, pixels);
    }

    readonly Bitmap snapshot;
    readonly Rectangle desktop, initialScreen;
    readonly int unit;
    Point start;
    Rectangle selection;
    bool dragging, tooSmall, activeOnce;

    ScreenSelection(Bitmap source, Rectangle bounds) {
        snapshot = source;
        desktop = bounds;
        initialScreen = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        initialScreen = new Rectangle(initialScreen.Left - bounds.Left, initialScreen.Top - bounds.Top,
                                      initialScreen.Width, initialScreen.Height);
        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Text = "框选截图";
        Cursor = Forms.Cursors.Cross;
        Bounds = bounds;
        SetStyle(Forms.ControlStyles.Opaque | Forms.ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = (long)bounds.Width * bounds.Height <= 16000000L;
        unit = Math.Max(1, Math.Min(3, (int)Math.Round(initialScreen.Height / 1200.0)));
    }
    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        Bounds = desktop;
        Activate();
        activeOnce = true;
    }
    protected override void OnDeactivate(EventArgs e) {
        base.OnDeactivate(e);
        if (activeOnce && DialogResult == Forms.DialogResult.None) DialogResult = Forms.DialogResult.Cancel;
    }
    protected override bool ProcessCmdKey(ref Forms.Message msg, Forms.Keys keyData) {
        if ((keyData & Forms.Keys.KeyCode) == Forms.Keys.Escape) {
            DialogResult = Forms.DialogResult.Cancel;
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    Point Bound(Point p) {
        return new Point(Math.Max(0, Math.Min(snapshot.Width - 1, p.X)),
                         Math.Max(0, Math.Min(snapshot.Height - 1, p.Y)));
    }
    protected override void OnMouseDown(Forms.MouseEventArgs e) {
        base.OnMouseDown(e);
        if (e.Button != Forms.MouseButtons.Left || dragging) return;
        start = Bound(e.Location);
        Capture = true;
        dragging = true;
        tooSmall = false;
        selection = new Rectangle(start.X, start.Y, 1, 1);
        Invalidate();
    }
    void SelectTo(Point cursor) {
        Point p = Bound(cursor);
        selection = Rectangle.FromLTRB(Math.Min(start.X, p.X), Math.Min(start.Y, p.Y),
                                       Math.Max(start.X, p.X) + 1, Math.Max(start.Y, p.Y) + 1);
    }
    protected override void OnMouseMove(Forms.MouseEventArgs e) {
        base.OnMouseMove(e);
        if (!dragging) return;
        Rectangle old = selection;
        SelectTo(e.Location);
        if (old == selection) return;
        Rectangle changed = Rectangle.Union(old, selection);
        changed.Inflate(200 * unit, 44 * unit);
        Invalidate(changed);
    }
    protected override void OnMouseUp(Forms.MouseEventArgs e) {
        base.OnMouseUp(e);
        if (e.Button == Forms.MouseButtons.Right) {
            DialogResult = Forms.DialogResult.Cancel;
            return;
        }
        if (!dragging || e.Button != Forms.MouseButtons.Left) return;
        SelectTo(e.Location);
        dragging = false;
        Capture = false;
        if (selection.Width < 8 || selection.Height < 8) {
            selection = Rectangle.Empty;
            tooSmall = true;
            Invalidate();
            return;
        }
        DialogResult = Forms.DialogResult.OK;
    }
    protected override void OnPaint(Forms.PaintEventArgs e) {
        Graphics g = e.Graphics;
        Rectangle clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, snapshot.Size));
        if (clip.IsEmpty) return;
        g.DrawImage(snapshot, clip, clip, GraphicsUnit.Pixel);
        GraphicsState state = g.Save();
        if (dragging) g.ExcludeClip(selection);
        using (Brush shade = new SolidBrush(Color.FromArgb(86, 8, 21, 29))) g.FillRectangle(shade, clip);
        g.Restore(state);
        if (dragging) {
            Rectangle edge = selection;
            edge.Inflate(unit, unit);
            using (Pen border = new Pen(Color.FromArgb(69, 248, 200), 2 * unit))
                g.DrawRectangle(border, edge.X, edge.Y, edge.Width - 1, edge.Height - 1);
        }
        string tip = dragging ? selection.Width + " × " + selection.Height + " 像素" :
            (tooSmall ? "选区太小，请重新框选" : "按住鼠标左键拖动框选，松开完成") + "    ·    Esc 或右键取消";
        using (Font font = new Font("Microsoft YaHei UI", 15 * unit, FontStyle.Regular, GraphicsUnit.Pixel)) {
            Size text = Forms.TextRenderer.MeasureText(tip, font);
            int w = text.Width + 26 * unit, h = text.Height + 14 * unit;
            int x = initialScreen.Left + (initialScreen.Width - w) / 2, y = initialScreen.Top + 24 * unit;
            if (dragging) {
                x = Math.Max(0, Math.Min(snapshot.Width - w, selection.Left));
                y = selection.Top - h - 4 * unit;
                if (y < 0) y = Math.Min(snapshot.Height - h, selection.Bottom + 4 * unit);
            }
            Rectangle badge = new Rectangle(x, y, w, h);
            using (Brush ink = new SolidBrush(Color.FromArgb(14, 60, 54))) g.FillRectangle(ink, badge);
            Forms.TextRenderer.DrawText(g, tip, font, badge, Color.White,
                Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter |
                Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix |
                Forms.TextFormatFlags.PreserveGraphicsClipping);
        }
    }
}
}
