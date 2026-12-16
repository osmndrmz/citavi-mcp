using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Provides 16x16 menu icons for Citavi's Tools > Citavi MCP menu and MCP serverInfo.icons.
    /// Lookup order: %APPDATA%\citavi-mcp\icons\ -> embedded Assets\Icons\ -> client .exe -> GDI+ fallback.
    /// </summary>
    internal static class MenuIcons
    {
        private const string ResourcePrefix = "CitaviMcp.AddOn.Icons.";

        private const string CitaviMcpSvg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 64 64\">" +
            "<defs><linearGradient id=\"bg\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\">" +
            "<stop offset=\"0%\" stop-color=\"#0B6EB8\"/><stop offset=\"100%\" stop-color=\"#074B82\"/></linearGradient></defs>" +
            "<rect x=\"2\" y=\"2\" width=\"60\" height=\"60\" rx=\"14\" fill=\"url(#bg)\"/>" +
            "<path d=\"M14 19c6-3 13-3 18 1 5-4 12-4 18-1v25c-6-3-13-3-18 1-5-4-12-4-18-1z\" fill=\"#ffffff\"/>" +
            "<path d=\"M32 20v25\" stroke=\"#0B6EB8\" stroke-width=\"2.6\" stroke-linecap=\"round\"/>" +
            "<circle cx=\"49\" cy=\"15\" r=\"8\" fill=\"#5CE1E6\" stroke=\"#074B82\" stroke-width=\"2.5\"/>" +
            "<circle cx=\"49\" cy=\"15\" r=\"3\" fill=\"#ffffff\"/>" +
            "</svg>";

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Image> Cache = new Dictionary<string, Image>(StringComparer.Ordinal);
        private static JArray _mcpServerIcons;

        public static JArray McpServerIcons()
        {
            lock (Sync)
            {
                if (_mcpServerIcons != null) return _mcpServerIcons;
                var arr = new JArray();

                try
                {
                    var pngBytes = ReadOverrideBytes("citavi-mcp.png");
                    if (pngBytes == null)
                    {
                        using (var bmp = CitaviMcpBitmap(64))
                        using (var ms = new MemoryStream())
                        {
                            bmp.Save(ms, ImageFormat.Png);
                            pngBytes = ms.ToArray();
                        }
                    }

                    var sizeLabel = ReadImageSizeLabel(pngBytes) ?? "64x64";
                    arr.Add(new JObject
                    {
                        ["src"] = "data:image/png;base64," + Convert.ToBase64String(pngBytes),
                        ["mimeType"] = "image/png",
                        ["sizes"] = new JArray(sizeLabel),
                    });
                }
                catch
                {
                    // Fall back to SVG only if PNG encoding/decoding fails.
                }

                var svgBytes = ReadOverrideBytes("citavi-mcp.svg") ?? Encoding.UTF8.GetBytes(CitaviMcpSvg);
                arr.Add(new JObject
                {
                    ["src"] = "data:image/svg+xml;base64," + Convert.ToBase64String(svgBytes),
                    ["mimeType"] = "image/svg+xml",
                    ["sizes"] = new JArray("any"),
                });

                _mcpServerIcons = arr;
                return _mcpServerIcons;
            }
        }

        public static Image CitaviMcp() => Cached("citavi_mcp", () => TryLoadOverrideBitmap16("citavi-mcp") ?? CitaviMcpBitmap(16));
        public static Image CitaviMcpLarge(int size = 64) => Cached("citavi_mcp_" + size, () => TryLoadOverrideBitmap("citavi-mcp", size) ?? CitaviMcpBitmap(size));
        public static Image Status() => CitaviMcp();
        public static Image CopyUrl() => Cached("copy_url", () => TryLoadOverrideBitmap16("copy_url") ?? DrawCopyUrlIcon());
        public static Image Config() => Cached("config", () => TryLoadOverrideBitmap16("config") ?? DrawConfigIcon());
        public static Image Log() => Cached("log", () => TryLoadOverrideBitmap16("log") ?? DrawLogIcon());
        public static Image Folder() => Cached("folder", () => TryLoadOverrideBitmap16("folder") ?? DrawFolderIcon());
        public static Image FulltextIndex() => Cached("fulltext_index", () => TryLoadOverrideBitmap16("fulltext_index") ?? DrawFulltextSearchIcon());
        public static Image IndexSelected() => Cached("index_selected", () => TryLoadOverrideBitmap16("index_selected") ?? DrawIndexSelectedIcon());
        public static Image IndexFiltered() => Cached("index_filtered", () => TryLoadOverrideBitmap16("index_filtered") ?? DrawIndexFilteredIcon());
        public static Image IndexUpdate() => Cached("index_update", () => TryLoadOverrideBitmap16("index_update") ?? DrawIndexUpdateIcon());
        public static Image IndexRebuild() => Cached("index_rebuild", () => TryLoadOverrideBitmap16("index_rebuild") ?? DrawIndexRebuildIcon());
        public static Image IndexClear() => Cached("index_clear", () => TryLoadOverrideBitmap16("index_clear") ?? DrawIndexClearIcon());

        public static Image ForClient(McpClientInfo client)
        {
            if (client == null) return null;
            return Cached("client:" + client.Id, () =>
                TryLoadOverrideBitmap16(client.Id)
                ?? TryExtractAppIcon(client.IconExePath)
                ?? DrawClientFallbackIcon(client.Id));
        }

        private static Image DrawClientFallbackIcon(string clientId)
        {
            if (clientId == "gemini_cli") return DrawGeminiSparkIcon();
            if (clientId == "codex") return DrawCodexIcon(16);
            return DrawTerminalBadgeIcon();
        }

        private static Image Cached(string key, Func<Image> factory)
        {
            lock (Sync)
            {
                if (Cache.TryGetValue(key, out var existing)) return existing;
                try
                {
                    var img = factory();
                    if (img != null) Cache[key] = img;
                    return img;
                }
                catch
                {
                    return null;
                }
            }
        }

        private static Image TryLoadOverrideBitmap16(string name) => TryLoadOverrideBitmap(name, 16);

        private static Image TryLoadOverrideBitmap(string name, int size)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            var png = ReadOverrideBytes(name + ".png");
            if (png != null)
            {
                try
                {
                    using (var ms = new MemoryStream(png))
                    using (var raw = Image.FromStream(ms))
                        return ScaleTo(raw, size);
                }
                catch { /* try .ico next */ }
            }

            var ico = ReadOverrideBytes(name + ".ico");
            if (ico != null)
            {
                try
                {
                    using (var ms = new MemoryStream(ico))
                    using (var icon = new Icon(ms))
                    using (var raw = icon.ToBitmap())
                        return ScaleTo(raw, size);
                }
                catch { /* fall back */ }
            }

            return null;
        }

        private static byte[] ReadOverrideBytes(string fileName)
        {
            try
            {
                var runtimePath = Path.Combine(BridgeConfig.Directory, "icons", fileName);
                if (File.Exists(runtimePath)) return File.ReadAllBytes(runtimePath);
            }
            catch
            {
                // Ignore runtime folder errors and check embedded resources.
            }

            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var target = ResourcePrefix + fileName;
                var resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => string.Equals(n, target, StringComparison.OrdinalIgnoreCase));
                if (resName == null) return null;

                using (var stream = asm.GetManifestResourceStream(resName))
                {
                    if (stream == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ReadImageSizeLabel(byte[] imageBytes)
        {
            try
            {
                using (var ms = new MemoryStream(imageBytes))
                using (var img = Image.FromStream(ms))
                    return $"{img.Width}x{img.Height}";
            }
            catch
            {
                return null;
            }
        }

        private static Image TryExtractAppIcon(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return null;
            try
            {
                using (var icon = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (icon == null) return null;
                    using (var raw = icon.ToBitmap())
                        return ScaleTo16(raw);
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap ScaleTo16(Image raw) => ScaleTo(raw, 16);

        private static Bitmap ScaleTo(Image raw, int size)
        {
            var bmp = NewCanvas(size);
            using (var g = HighQualityGraphics(bmp))
                g.DrawImage(raw, new Rectangle(0, 0, size, size));
            return bmp;
        }

        private static Bitmap CitaviMcpBitmap(int size)
        {
            var bmp = NewCanvas(size);
            var s = size / 64f;
            using (var g = HighQualityGraphics(bmp))
            {
                var rect = new RectangleF(2 * s, 2 * s, 60 * s, 60 * s);
                using (var path = RoundedRect(rect, 14 * s))
                using (var bg = new LinearGradientBrush(rect, Color.FromArgb(11, 110, 184), Color.FromArgb(7, 75, 130), LinearGradientMode.Vertical))
                {
                    g.FillPath(bg, path);
                }

                // Stylized open book / citation pages in crisp white
                using (var bookPath = new GraphicsPath())
                {
                    bookPath.AddLines(new[]
                    {
                        new PointF(14 * s, 20 * s),
                        new PointF(31 * s, 22 * s),
                        new PointF(31 * s, 47 * s),
                        new PointF(14 * s, 44 * s),
                    });
                    bookPath.CloseFigure();
                    bookPath.AddLines(new[]
                    {
                        new PointF(50 * s, 20 * s),
                        new PointF(33 * s, 22 * s),
                        new PointF(33 * s, 47 * s),
                        new PointF(50 * s, 44 * s),
                    });
                    bookPath.CloseFigure();
                    g.FillPath(Brushes.White, bookPath);
                }

                // Cyan MCP connection node badge at top-right
                var node = new RectangleF(41 * s, 7 * s, 16 * s, 16 * s);
                using (var border = new Pen(Color.FromArgb(7, 75, 130), Math.Max(1.4f, 2.5f * s)))
                using (var cyan = new SolidBrush(Color.FromArgb(92, 225, 230)))
                {
                    g.FillEllipse(cyan, node);
                    g.DrawEllipse(border, node);
                }
                var inner = new RectangleF(46 * s, 12 * s, 6 * s, 6 * s);
                g.FillEllipse(Brushes.White, inner);
            }
            return bmp;
        }

        private static Image DrawGeminiSparkIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var path = new GraphicsPath())
            using (var brush = new LinearGradientBrush(
                new Rectangle(1, 1, 14, 14),
                Color.FromArgb(78, 140, 255),
                Color.FromArgb(139, 92, 246),
                LinearGradientMode.ForwardDiagonal))
            {
                path.AddPolygon(new[]
                {
                    new PointF(8f, 1f),
                    new PointF(10f, 6f),
                    new PointF(15f, 8f),
                    new PointF(10f, 10f),
                    new PointF(8f, 15f),
                    new PointF(6f, 10f),
                    new PointF(1f, 8f),
                    new PointF(6f, 6f),
                });
                g.FillPath(brush, path);
            }
            return bmp;
        }

        internal static Bitmap DrawCodexIcon(int size = 16)
        {
            var bmp = NewCanvas(size);
            var s = size / 64f;
            using (var g = HighQualityGraphics(bmp))
            {
                var rect = new RectangleF(2 * s, 2 * s, 60 * s, 60 * s);
                using (var path = RoundedRect(rect, 14 * s))
                using (var bg = new LinearGradientBrush(rect, Color.FromArgb(16, 24, 40), Color.FromArgb(31, 41, 55), LinearGradientMode.Vertical))
                {
                    g.FillPath(bg, path);
                }

                float a = 5.2f * s;
                float r = 7.4f * s;
                float L = (1.5f * r + 0.5f * a) / 0.8660254f;
                float startY = a * 0.5773503f;
                float stroke = Math.Max(1.3f, 3.6f * s);

                using (var pen = new Pen(Color.White, stroke)
                {
                    LineJoin = LineJoin.Round,
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                })
                {
                    for (var k = 0; k < 6; k++)
                    {
                        var state = g.Save();
                        g.TranslateTransform(32 * s, 32 * s);
                        g.RotateTransform(k * 60f);
                        using (var petalPath = new GraphicsPath())
                        {
                            petalPath.AddLine(-a, startY, -a, -L);
                            petalPath.AddArc(-a, -L - r, 2 * r, 2 * r, 180f, 240f);
                            g.DrawPath(pen, petalPath);
                        }
                        g.Restore(state);
                    }
                }
            }
            return bmp;
        }

        private static Image DrawTerminalBadgeIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            {
                using (var bg = RoundedRect(new RectangleF(1f, 2f, 14f, 12f), 2.5f))
                using (var fill = new SolidBrush(Color.FromArgb(45, 55, 72)))
                {
                    g.FillPath(fill, bg);
                }
                using (var pen = new Pen(Color.FromArgb(92, 225, 230), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 4f, 5.5f, 6.8f, 8f);
                    g.DrawLine(pen, 6.8f, 8f, 4f, 10.5f);
                    g.DrawLine(pen, 8.2f, 10.5f, 12f, 10.5f);
                }
            }
            return bmp;
        }

        private static Image DrawStatusIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var fill = new SolidBrush(Color.FromArgb(24, 118, 210)))
            {
                g.FillEllipse(fill, 1.5f, 1.5f, 13f, 13f);
                g.FillEllipse(Brushes.White, 7f, 4f, 2f, 2f);
                using (var pen = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, 8f, 7.5f, 8f, 11.8f);
            }
            return bmp;
        }

        private static Image DrawCopyUrlIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(65, 80, 95), 1.3f))
            using (var accent = new SolidBrush(Color.FromArgb(11, 110, 184)))
            {
                g.DrawRectangle(pen, 3f, 3.5f, 7.5f, 9f);
                g.FillRectangle(Brushes.White, 5.5f, 5f, 7.5f, 9f);
                g.DrawRectangle(pen, 5.5f, 5f, 7.5f, 9f);
                g.FillRectangle(accent, 7.2f, 7.5f, 4.2f, 1.4f);
                g.FillRectangle(accent, 7.2f, 10f, 4.2f, 1.4f);
            }
            return bmp;
        }

        private static Image DrawConfigIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(75, 90, 105), 1.3f))
            using (var accent = new SolidBrush(Color.FromArgb(11, 110, 184)))
            {
                g.FillRectangle(Brushes.White, 2.5f, 1.5f, 10f, 13f);
                g.DrawRectangle(pen, 2.5f, 1.5f, 10f, 13f);
                g.FillRectangle(accent, 4.5f, 4.5f, 6f, 1.4f);
                g.FillRectangle(accent, 4.5f, 7.5f, 6f, 1.4f);
                g.FillRectangle(accent, 4.5f, 10.5f, 4f, 1.4f);
                g.FillEllipse(accent, 10f, 9.5f, 4.5f, 4.5f);
            }
            return bmp;
        }

        private static Image DrawLogIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(75, 90, 105), 1.3f))
            using (var linePen = new Pen(Color.FromArgb(120, 135, 150), 1.2f))
            {
                g.FillRectangle(Brushes.White, 2.5f, 1.5f, 11f, 13f);
                g.DrawRectangle(pen, 2.5f, 1.5f, 11f, 13f);
                g.DrawLine(linePen, 4.5f, 4.5f, 11.5f, 4.5f);
                g.DrawLine(linePen, 4.5f, 7.5f, 11.5f, 7.5f);
                g.DrawLine(linePen, 4.5f, 10.5f, 9.5f, 10.5f);
            }
            return bmp;
        }

        private static Image DrawFolderIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var tab = new SolidBrush(Color.FromArgb(217, 155, 38)))
            using (var body = new SolidBrush(Color.FromArgb(245, 188, 66)))
            using (var border = new Pen(Color.FromArgb(184, 125, 20), 1.1f))
            {
                g.FillRectangle(tab, 1.5f, 3f, 5.5f, 3f);
                using (var rect = RoundedRect(new RectangleF(1.5f, 4.5f, 13f, 9f), 1.5f))
                {
                    g.FillPath(body, rect);
                    g.DrawPath(border, rect);
                }
            }
            return bmp;
        }

        private static Image DrawFulltextSearchIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var ring = new Pen(Color.FromArgb(11, 110, 184), 1.8f))
            using (var handle = new Pen(Color.FromArgb(7, 75, 130), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.FillEllipse(Brushes.White, 2f, 2f, 8.5f, 8.5f);
                g.DrawEllipse(ring, 2f, 2f, 8.5f, 8.5f);
                g.DrawLine(handle, 9.2f, 9.2f, 13.8f, 13.8f);
            }
            return bmp;
        }

        private static Image DrawIndexSelectedIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(65, 80, 95), 1.2f))
            using (var accent = new SolidBrush(Color.FromArgb(22, 163, 74)))
            {
                g.FillRectangle(Brushes.White, 2f, 1.5f, 9.5f, 12.5f);
                g.DrawRectangle(pen, 2f, 1.5f, 9.5f, 12.5f);
                g.FillEllipse(accent, 8.5f, 8.5f, 6.5f, 6.5f);
                using (var plus = new Pen(Color.White, 1.4f))
                {
                    g.DrawLine(plus, 11.75f, 10f, 11.75f, 13.5f);
                    g.DrawLine(plus, 10f, 11.75f, 13.5f, 11.75f);
                }
            }
            return bmp;
        }

        private static Image DrawIndexFilteredIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var fill = new SolidBrush(Color.FromArgb(11, 110, 184)))
            {
                g.FillPolygon(fill, new[]
                {
                    new PointF(2f, 2.5f),
                    new PointF(14f, 2.5f),
                    new PointF(9.3f, 8f),
                    new PointF(9.3f, 13.5f),
                    new PointF(6.7f, 12.2f),
                    new PointF(6.7f, 8f),
                });
            }
            return bmp;
        }

        private static Image DrawIndexUpdateIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(11, 110, 184), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new SolidBrush(Color.FromArgb(11, 110, 184)))
            {
                g.DrawArc(pen, 2.5f, 2.5f, 11f, 11f, -45f, 250f);
                g.FillPolygon(fill, new[] { new PointF(12.5f, 2f), new PointF(14f, 6.2f), new PointF(9.8f, 5.2f) });
            }
            return bmp;
        }

        private static Image DrawIndexRebuildIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(217, 119, 6), 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new SolidBrush(Color.FromArgb(217, 119, 6)))
            {
                g.DrawArc(pen, 2.5f, 2.5f, 11f, 11f, 0f, 280f);
                g.FillPolygon(fill, new[] { new PointF(13.8f, 8.2f), new PointF(10.8f, 5.2f), new PointF(10.2f, 9.5f) });
            }
            return bmp;
        }

        private static Image DrawIndexClearIcon()
        {
            var bmp = NewCanvas(16);
            using (var g = HighQualityGraphics(bmp))
            using (var pen = new Pen(Color.FromArgb(220, 38, 38), 1.8f) { StartCap = LineCap.Round })
            {
                g.DrawLine(pen, 3.5f, 3.5f, 12.5f, 12.5f);
                g.DrawLine(pen, 12.5f, 3.5f, 3.5f, 12.5f);
            }
            return bmp;
        }

        private static Bitmap NewCanvas(int size) => new Bitmap(size, size, PixelFormat.Format32bppArgb);

        private static Graphics HighQualityGraphics(Bitmap bmp)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            return g;
        }

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
