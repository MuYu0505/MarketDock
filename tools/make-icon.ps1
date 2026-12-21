# Generates the MarketDock multi-resolution ICO (PNG-compressed frames).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out = Join-Path $root 'assets\app.ico'
$preview = Join-Path $root 'assets\icon-256.png'
$code = @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

public static class MarketDockIconMaker {
    static GraphicsPath RoundRect(RectangleF r, float rad) {
        float d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    static Bitmap Draw(int size) {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size / 256f, size / 256f);
            var outer = RoundRect(new RectangleF(8, 8, 240, 240), 57);
            using (var bg = new LinearGradientBrush(new PointF(12, 10), new PointF(246, 248), Color.FromArgb(255, 25, 70, 88), Color.FromArgb(255, 8, 24, 41))) {
                g.FillPath(bg, outer);
            }
            using (var glow = new Pen(Color.FromArgb(38, 99, 226, 255), 5)) {
                var inner = RoundRect(new RectangleF(17, 17, 222, 222), 49);
                g.DrawPath(glow, inner);
            }
            using (var border = new LinearGradientBrush(new PointF(15, 12), new PointF(235, 245), Color.FromArgb(255, 89, 234, 219), Color.FromArgb(255, 87, 162, 255))) {
                using (var pen = new Pen(border, 8)) g.DrawPath(pen, outer);
            }
            // muted mini candlesticks
            float[] xs = { 66, 108, 151, 193 };
            float[] tops = { 156, 114, 134, 83 };
            float[] bots = { 198, 167, 188, 149 };
            for (int i = 0; i < xs.Length; i++) {
                using (var wick = new Pen(Color.FromArgb(90, 112, 184, 224), 6)) {
                    g.DrawLine(wick, xs[i] + 11, tops[i] - 13, xs[i] + 11, bots[i] + 12);
                }
                using (var body = new SolidBrush(Color.FromArgb(84, 117, 177, 222))) {
                    g.FillRectangle(body, xs[i], tops[i], 22, bots[i] - tops[i]);
                }
            }
            // bright rising price line
            PointF[] pts = { new PointF(51, 171), new PointF(94, 134), new PointF(132, 151), new PointF(165, 106), new PointF(204, 88) };
            using (var lineBrush = new LinearGradientBrush(new PointF(45, 175), new PointF(210, 82), Color.FromArgb(255, 113, 250, 231), Color.FromArgb(255, 112, 188, 255))) {
                using (var pen = new Pen(lineBrush, 15)) {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
                // arrow head
                g.FillPolygon(lineBrush, new PointF[] { new PointF(203, 68), new PointF(224, 83), new PointF(200, 106) });
                using (var dot = new SolidBrush(Color.FromArgb(255, 185, 255, 244))) g.FillEllipse(dot, 46.5f, 166.5f, 9, 9);
                using (var dot2 = new SolidBrush(Color.FromArgb(255, 192, 235, 255))) g.FillEllipse(dot2, 90, 130.5f, 8, 8);
            }
        }
        return bmp;
    }
    public static void SaveIco(string icoPath, string previewPath) {
        int[] sizes = { 256, 128, 64, 48, 32, 24, 16 };
        var frames = new List<byte[]>();
        foreach (int s in sizes) {
            using (var bmp = Draw(s)) {
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); frames.Add(ms.ToArray()); }
                if (s == 256) bmp.Save(previewPath, ImageFormat.Png);
            }
        }
        using (var fs = new FileStream(icoPath, FileMode.Create, FileAccess.Write))
        using (var w = new BinaryWriter(fs)) {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((ushort)1); w.Write((ushort)32);
                w.Write((uint)frames[i].Length); w.Write((uint)offset);
                offset += frames[i].Length;
            }
            foreach (var f in frames) w.Write(f);
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
[MarketDockIconMaker]::SaveIco($out, $preview)
Write-Host "已生成 $out"
