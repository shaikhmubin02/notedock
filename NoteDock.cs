// NoteDock - a tiny edge-docked quick-notes panel for Windows.
// Single source file; compiles with the csc.exe that ships with Windows (.NET Framework 4.x).
// Notes are plain .txt files on disk. No installer, no service, no network.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WF = System.Windows.Forms;
using D = System.Drawing;

namespace NoteDock
{
    public static class Program
    {
        static System.Threading.Mutex _mutex;

        [STAThread]
        public static void Main()
        {
            bool created;
            _mutex = new System.Threading.Mutex(true, "NoteDock_SingleInstance_v1", out created);
            if (!created) return;

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var win = new DockWindow();
            win.Show();
            app.Run();
        }
    }

    // ------------------------------------------------------------------ config

    public class Config
    {
        public string Side = "right";
        // Where the panel lives: "edge" docked to a screen edge, "center" floating in the
        // middle of the screen, "full" filling the work area.
        public string Layout = "edge";
        // "system" follows Windows and is the default; "light" and "dark" pin it.
        public string Theme = "system";
        // "system" follows the Windows UI language; any code in the lang folder pins it.
        public string Lang = "system";   // zh layer: Eric-Don - github.com/EricDon23
        public bool Pinned = false;
        public bool HoverOpen = true;
        public bool DoubleTap = true;       // tap Ctrl twice to open or close
        public bool ShowTab = true;         // the sliver left at the screen edge
        public double HeightRatio = 0.72;   // open height, as a fraction of the screen
        public double TabHeight = 120;      // closed height, in pixels
        public double AnimMs = 110;         // open transition, ms (0 = fully instant)
        public string NotesDir = "";

        static string _dir;

        public static string StateDir()
        {
            if (_dir != null) return _dir;
            string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            try
            {
                string probe = Path.Combine(exeDir, ".ndwrite");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                _dir = exeDir;
            }
            catch
            {
                _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NoteDock");
                try { Directory.CreateDirectory(_dir); } catch { }
            }
            return _dir;
        }

        static string IniPath() { return Path.Combine(StateDir(), "notedock.ini"); }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(IniPath())) return c;
                foreach (string raw in File.ReadAllLines(IniPath()))
                {
                    // Notepad writes a BOM; don't let it swallow the first setting.
                    string line = raw;
                    if (line.Length > 0 && line[0] == (char)0xFEFF) line = line.Substring(1);
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant();
                    string v = line.Substring(i + 1).Trim();
                    if (k == "side") c.Side = (v == "left") ? "left" : "right";
                    else if (k == "layout")
                        c.Layout = (v == "center" || v == "centre") ? "center"
                                 : (v == "full") ? "full" : "edge";
                    else if (k == "theme")
                        c.Theme = (v == "dark") ? "dark" : (v == "light") ? "light" : "system";
                    else if (k == "lang")
                        c.Lang = Loc.Known(v) ? v : "system";   // zh layer: Eric-Don - github.com/EricDon23
                    else if (k == "pinned") c.Pinned = (v == "1");
                    else if (k == "hoveropen") c.HoverOpen = (v != "0");
                    else if (k == "doubletap") c.DoubleTap = (v != "0");
                    else if (k == "showtab") c.ShowTab = (v != "0");
                    else if (k == "notesdir") c.NotesDir = v;
                    else if (k == "heightratio")
                    {
                        double d;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0.3 && d <= 1.0)
                            c.HeightRatio = d;
                    }
                    else if (k == "tabheight")
                    {
                        double d;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 40 && d <= 900)
                            c.TabHeight = d;
                    }
                    else if (k == "animms")
                    {
                        double d;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d <= 600)
                            c.AnimMs = d;
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# NoteDock settings");
                sb.AppendLine("side=" + Side);
                sb.AppendLine("layout=" + Layout);
                sb.AppendLine("theme=" + Theme);
                sb.AppendLine("lang=" + Lang);   // zh layer: Eric-Don - github.com/EricDon23
                sb.AppendLine("pinned=" + (Pinned ? "1" : "0"));
                sb.AppendLine("hoveropen=" + (HoverOpen ? "1" : "0"));
                sb.AppendLine("doubletap=" + (DoubleTap ? "1" : "0"));
                sb.AppendLine("showtab=" + (ShowTab ? "1" : "0"));
                sb.AppendLine("heightratio=" + HeightRatio.ToString("0.00", CultureInfo.InvariantCulture));
                sb.AppendLine("tabheight=" + TabHeight.ToString("0", CultureInfo.InvariantCulture));
                sb.AppendLine("animms=" + AnimMs.ToString("0", CultureInfo.InvariantCulture));
                sb.AppendLine("notesdir=" + NotesDir);
                File.WriteAllText(IniPath(), sb.ToString());
            }
            catch { }
        }

        public string ResolvedNotesDir()
        {
            string d = NotesDir;
            if (string.IsNullOrEmpty(d))
                d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NoteDock");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }
    }

    // ------------------------------------------------------------------- notes

    public class Note
    {
        public string Path;
        public string Text = "";
        public bool IsScratch;
        public DateTime Touched;   // last modified; drives dock ordering

        // The title is the note's NAME - nothing more. It is deliberately independent of
        // the body: typing in the note must never rewrite the header underneath you.
        public string Title()
        {
            if (IsScratch) return Loc.T("Scratch");
            string t = System.IO.Path.GetFileNameWithoutExtension(Path);
            return string.IsNullOrEmpty(t) ? Loc.T("Untitled") : t;
        }

        public static string Sanitize(string title)
        {
            var sb = new StringBuilder();
            char[] bad = System.IO.Path.GetInvalidFileNameChars();
            foreach (char ch in title)
                sb.Append(Array.IndexOf(bad, ch) >= 0 ? ' ' : ch);
            string s = sb.ToString().Trim().TrimEnd('.').Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            if (s.Length > 48) s = s.Substring(0, 48).Trim();
            if (s.Length == 0) s = Loc.T("Untitled");
            return s;
        }
    }

    // ---------------------------------------------------------------- language
    // zh layer by Eric-Don - github.com/EricDon23, laid over upstream NoteDock (MIT,
    // shaikhmubin02/notedock). The same shape as Theme: "system" follows the Windows UI
    // language and switches with it, while any code the lang folder carries pins it.
    // English is the key and the fallback - a key that has not been translated yet simply
    // comes back as English, so a half-finished translation still runs instead of
    // printing blanks. The words themselves are files, one per language, so the panel
    // does not grow a dictionary for every country that reads it.

    // Every word the panel prints is an English string; every language is a file in the
    // lang folder saying what those strings read like in it. A file is one flat JSON
    // object - the English string as the key, its translation as the value - plus the
    // three things only a file knows: _code, what goes into the ini; _name, what the
    // language calls itself; _order, where it sits in the menu. No parser library, for
    // the same reason there is no installer: a dependency would outweigh the program.
    // zh layer: Eric-Don - github.com/EricDon23
    public static class Loc
    {
        // The language in effect, already resolved: "system" never gets this far, so
        // there is always a code to print on the settings button and a table to read.
        static string code = "en";

        // Every language the folder carries, in menu order: the code that goes into the
        // ini, then the name the language calls itself - written in its own language, the
        // way a language list always is. Both come from the files, so adding one is a file
        // and nothing else: no other code knows how many there are.
        public static readonly string[][] Langs;

        // One table per code, each a word list keyed by the English string it stands for.
        // English is the key language and is always here, because it is what every other
        // table falls back to, line by line.
        static readonly Dictionary<string, Dictionary<string, string>> Tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        static Loc() { Langs = Scan(); }

        // Where the word lists live: beside the ini, so a copy of the exe with its lang
        // folder is a portable install carrying the languages it was copied with.
        public static string Dir() { return Path.Combine(Config.StateDir(), "lang"); }

        // What the settings button prints on its face.
        public static string Code { get { return code; } }

        public static string Name(string l)
        {
            for (int i = 0; i < Langs.Length; i++)
                if (Langs[i][0] == l) return Langs[i][1];
            return l;
        }

        // Whether a code is one of ours. Config asks before it keeps a value, so an ini
        // written by a newer build cannot hand this one a language it would print blanks in.
        public static bool Known(string l)
        {
            for (int i = 0; i < Langs.Length; i++)
                if (Langs[i][0] == l) return true;
            return false;
        }

        public static void Set(string lang)
        {
            string l = (lang ?? "").Trim().ToLowerInvariant();
            if (l == "system" || l.Length == 0)
            {
                // Windows' own answer, region included: zh-TW and zh-HK are not the same
                // words as zh-CN, so the full name gets the first chance to match.
                l = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
                if (!Known(l))
                {
                    l = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                    string r = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
                    if (l == "zh" && (r.EndsWith("-tw") || r.EndsWith("-hk") || r.EndsWith("-mo")))
                        l = "zh-hant";
                }
            }
            if (!Known(l)) l = "en";            // nothing matched: stay on the key language
            code = l;
        }

        public static string T(string en, object arg)
        {
            return string.Format(T(en), arg);
        }

        public static string T(string en)
        {
            if (string.IsNullOrEmpty(en)) return en;
            Dictionary<string, string> t;
            string s;
            if (Tables.TryGetValue(code, out t) && t.TryGetValue(en, out s) && s.Length > 0) return s;
            if (code != "en" && Tables.TryGetValue("en", out t) && t.TryGetValue(en, out s) && s.Length > 0) return s;
            return en;                          // the key is the English word itself
        }

        // Read every *.json in the folder. Nothing here can cost the user their notes: a
        // file that does not parse, or does not say which language it is, is skipped and
        // the rest still load - a bad word list is one language missing, not a dead panel.
        static string[][] Scan()
        {
            var found = new List<string[]>();   // code, name, and _order as text
            try
            {
                foreach (string f in Directory.GetFiles(Dir(), "*.json"))
                {
                    try
                    {
                        var t = Read(File.ReadAllText(f, Encoding.UTF8));
                        string c, n;
                        if (!t.TryGetValue("_code", out c) || !t.TryGetValue("_name", out n)) continue;
                        c = c.Trim().ToLowerInvariant();
                        n = n.Trim();
                        if (c.Length == 0 || n.Length == 0 || Tables.ContainsKey(c)) continue;
                        string o;
                        if (!t.TryGetValue("_order", out o)) o = "999";
                        Tables[c] = t;
                        found.Add(new string[] { c, n, o });
                    }
                    catch { }
                }
            }
            catch { }

            // English is the key language and every other table's last resort, so it is
            // here whether or not its file is: an empty table still answers "the key".
            if (!Tables.ContainsKey("en"))
            {
                Tables["en"] = new Dictionary<string, string>(StringComparer.Ordinal);
                found.Add(new string[] { "en", "English", "30" });
            }

            found.Sort(delegate(string[] a, string[] b)
            {
                int x, y;
                int.TryParse(a[2], out x);
                int.TryParse(b[2], out y);
                if (x != y) return x.CompareTo(y);
                return string.Compare(a[0], b[0], StringComparison.Ordinal);
            });

            var langs = new string[found.Count][];
            for (int i = 0; i < found.Count; i++)
                langs[i] = new string[] { found[i][0], found[i][1] };
            return langs;
        }

        // A word list is one flat object of string to string, so reading it is a single
        // pass with no tree to build: keys and values quoted, everything else skipped.
        static Dictionary<string, string> Read(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            int i = s.IndexOf('{');
            if (i < 0) return d;
            i++;
            while (i < s.Length)
            {
                while (i < s.Length && s[i] != '"' && s[i] != '}') i++;
                if (i >= s.Length || s[i] == '}') break;
                string k = Quoted(s, ref i);
                while (i < s.Length && s[i] != ':' && s[i] != '}') i++;
                if (i >= s.Length || s[i] != ':') break;
                i++;
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i >= s.Length) break;
                if (s[i] == '"') { d[k] = Quoted(s, ref i); continue; }
                // Anything that is not a quoted string: read the bare token to its comma.
                // _order is a number, and a number read as a key would shift the whole file
                // one entry out of step - every word landing on its neighbour's name.
                int at = i;
                while (i < s.Length && s[i] != ',' && s[i] != '}') i++;
                d[k] = s.Substring(at, i - at).Trim();
            }
            return d;
        }

        // One JSON string, escapes and all. An escape it does not know passes its letter
        // through rather than failing the file: a stray backslash should cost one line,
        // not a whole language.
        static string Quoted(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;                                        // the opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\' || i >= s.Length) { sb.Append(c); continue; }
                char e = s[i++];
                if (e == 'n') sb.Append('\n');
                else if (e == 't') sb.Append('\t');
                else if (e == 'r') sb.Append('\r');
                else if (e == 'u' && i + 4 <= s.Length)
                {
                    int cp;
                    if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cp))
                    {
                        sb.Append((char)cp);
                        i += 4;
                    }
                }
                else sb.Append(e);
            }
            return sb.ToString();
        }
    }

    // ------------------------------------------------------------------ window

    public class DockWindow : Window
    {
        const double PanelW     = 348;   // full panel width, docked to an edge
        const double CenterW    = 760;   // floating in the middle: width
        const double CenterH    = 620;   // floating in the middle: height
        const double ColumnW    = 700;   // widest a column of text is allowed to get
        const double HandleW    = 12;    // sliver that stays at the screen edge
        const double TileBase   = 34;    // dock tile size at rest
        const double TileGap    = 8;
        const double DockGlassH = 52;
        const double DockAreaH  = 104;
        const double Pad        = 16;    // one spacing unit; everything is 8/16 off this
        const double HeaderH    = 48;
        const double DockMargin = 14;    // capsule inset from the panel edges
        const double DockInset  = 22;    // tile inset: 8px of breathing room inside the capsule
        const double MinBasis   = 24;    // smallest a tile is allowed to shrink to
        const double DockPadIn  = 10;    // capsule padding around the tile row
        const double BodySize   = 13.5;
        const double MaxMag     = 0.62;  // macOS-style magnification amount

        // Apple's own UI stack, in Apple's own order, with the nearest thing Windows
        // ships at the end. SF Pro is a free download, so anyone who has installed it
        // gets real San Francisco; everyone else lands on Segoe UI Variable. The script
        // faces are named last for the same reason - each only ever answers for glyphs the
        // ones before it do not have, so Latin text still lands on SF Pro or Segoe, and the
        // list can carry every language the lang folder offers without moving that first
        // glyph.   // zh layer: Eric-Don - github.com/EricDon23
        static readonly FontFamily UiFont   = new FontFamily(
            "SF Pro Text, SF Pro Display, SF Pro, Helvetica Neue, Segoe UI Variable Text, Segoe UI, " +
            "Microsoft YaHei UI, Microsoft JhengHei UI, Yu Gothic UI, Malgun Gothic, Nirmala UI, Leelawadee UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        // Pin the marker glyphs to one font. Left to fallback, U+2611 resolves from Segoe
        // UI Emoji as a heavy filled box while U+2610 comes from elsewhere as a thin
        // outline - the two end up wildly mismatched.
        static readonly FontFamily SymbolFont = new FontFamily("Segoe UI Symbol");

        // Liquid glass: every surface is a translucent slab with a bright specular rim
        // along its top edge fading to nothing at the bottom, floated over the real DWM
        // backdrop blur. The rims and veils are plain white light - a material effect,
        // not a colour - and every actual colour is Apple's system palette:
        //   text        label / secondaryLabel / tertiaryLabel
        //   quiet fills the systemFill steps
        //   chips       systemGray4-6
        //   hairlines   separator
        //   accent      systemBlue, #007AFF light and #0A84FF dark
        Brush Ink, Ink60, Ink40, Accent, TextSel, Hover, Divider, Rim;
        Brush Glass, GlassBd, Pill, PillHot, AddBg, AddBd;
        Brush TileBg, TileRim, TileInk, SelBg, SelRim, SelInk;
        Brush PanelGlass, PanelSolid, SheetBg;
        // System Settings is built from grouped cards: a recessed page with raised
        // rounded cards on it, one shade apart. Red is Apple's destructive tint.
        Brush GroupedBg, CardBg, Danger;
        string ThumbHex;
        bool DarkChrome;

        // Anything drawn on top of the accent fill. macOS turns it white: full strength
        // for the content, knocked back for the little surfaces underneath it.
        static readonly Brush OnAccent   = Frz("#FFFFFFFF");
        static readonly Brush OnAccent70 = Frz("#B3FFFFFF");
        static readonly Brush OnAccentBg = Frz("#26FFFFFF");
        static readonly Brush OnAccentBd = Frz("#59FFFFFF");

        // Vertical gradient, top colour to bottom colour. The workhorse of the glass look.
        static Brush VGrad(string top, string bottom)
        {
            var conv = new BrushConverter();
            var a = (SolidColorBrush)conv.ConvertFromString(top);
            var b = (SolidColorBrush)conv.ConvertFromString(bottom);
            var g = new LinearGradientBrush(a.Color, b.Color, 90);
            g.Freeze();
            return g;
        }

        // The appearance to draw. "system" is the default and means: whatever Windows
        // is set to at this moment - the app follows it as it changes.
        bool WantDark()
        {
            if (cfg.Theme == "dark") return true;
            if (cfg.Theme == "light") return false;
            return Native.SystemDark();
        }

        void ApplyTheme()
        {
            if (WantDark())
            {
                // label, then secondaryLabel and tertiaryLabel: white tinted #EBEBF5 at
                // 60% and 30%, which is how Apple greys text down on a dark background.
                Ink   = Frz("#FFFFFFFF"); Ink60 = Frz("#99EBEBF5"); Ink40 = Frz("#4DEBEBF5");
                Accent = Frz("#0A84FF");        // systemBlue (dark)
                TextSel = Frz("#3F638B");       // selectedTextBackground (dark)
                Hover = Frz("#2E767680");       // quaternarySystemFill
                Divider = Frz("#A6545458");     // separator
                Rim   = VGrad("#4DFFFFFF", "#0AFFFFFF");
                // The tray must sit BELOW the tiles, as it does in light mode. Previously
                // both landed around #2E3035 and the chips dissolved into the capsule.
                Glass = VGrad("#12FFFFFF", "#04FFFFFF");
                GlassBd = VGrad("#3DFFFFFF", "#0AFFFFFF");
                Pill  = Frz("#4DEBEBF5"); PillHot = Frz("#99EBEBF5");
                AddBg = VGrad("#3D767680", "#1F767680"); AddBd = VGrad("#42FFFFFF", "#0DFFFFFF");
                TileBg  = VGrad("#3A3A3C", "#2C2C2E");         // systemGray4 -> systemGray5
                TileRim = VGrad("#4DFFFFFF", "#0DFFFFFF");
                TileInk = Frz("#99EBEBF5");
                // The selected chip is the accent, the way macOS fills a selected row.
                SelBg   = VGrad("#0A84FF", "#0066D6");
                SelRim  = VGrad("#B3FFFFFF", "#26FFFFFF");
                SelInk  = Frz("#FFFFFFFF");
                PanelGlass = VGrad("#A62C2C2E", "#B81C1C1E");  // systemGray5 -> systemGray6
                PanelSolid = VGrad("#F52C2C2E", "#FA1C1C1E");
                SheetBg = Frz("#FF2C2C2E");     // fully opaque: nothing bleeds through
                GroupedBg = Frz("#FF1C1C1E");   // systemGroupedBackground
                CardBg  = Frz("#FF2C2C2E");     // secondarySystemGroupedBackground
                Danger  = Frz("#FF453A");       // systemRed (dark)
                ThumbHex = "#4DEBEBF5";
                DarkChrome = true;
            }
            else
            {
                // label is flat black on iOS; the greys under it are #3C3C43 at 60% and
                // 30%, so they pick up a trace of the paper instead of going muddy.
                Ink   = Frz("#FF000000"); Ink60 = Frz("#993C3C43"); Ink40 = Frz("#4D3C3C43");
                Accent = Frz("#007AFF");        // systemBlue (light)
                TextSel = Frz("#B3D7FF");       // selectedTextBackground (light)
                Hover = Frz("#14747480");       // quaternarySystemFill
                Divider = Frz("#4A3C3C43");     // separator
                Rim   = VGrad("#D9FFFFFF", "#14000000");
                Glass = VGrad("#26787880", "#14787880");   // systemFill: tiles read above it
                GlassBd = VGrad("#F2FFFFFF", "#1A000000");
                Pill  = Frz("#4D3C3C43"); PillHot = Frz("#993C3C43");
                AddBg = VGrad("#1F767680", "#0F747480"); AddBd = VGrad("#FFFFFFFF", "#1F000000");
                TileBg  = VGrad("#FFFFFFFF", "#F2F2F7");       // systemBackground -> Gray6
                TileRim = VGrad("#FFFFFFFF", "#1F000000");
                TileInk = Frz("#993C3C43");
                SelBg   = VGrad("#007AFF", "#005FD1");
                SelRim  = VGrad("#80FFFFFF", "#1F000000");
                SelInk  = Frz("#FFFFFFFF");
                PanelGlass = VGrad("#DEFFFFFF", "#D1F2F2F7");
                PanelSolid = VGrad("#FCFFFFFF", "#FCF2F2F7");
                SheetBg = Frz("#FFFFFFFF");     // fully opaque: nothing bleeds through
                GroupedBg = Frz("#FFF2F2F7");   // systemGroupedBackground
                CardBg  = Frz("#FFFFFFFF");     // secondarySystemGroupedBackground
                Danger  = Frz("#FF3B30");       // systemRed (light)
                ThumbHex = "#4D3C3C43";
                DarkChrome = false;
            }
        }

        Config cfg;
        readonly List<Note> notes = new List<Note>();
        Note current;

        Border root, dockGlass, pinBtn;
        Grid shell, content;
        TextBlock savedFlash, hoverLabel, hint, titleHint;
        RichTextBox editor;
        TextBox titleBox;
        Popup slashPopup;
        StackPanel slashList;
        Border settingsSheet, shortcutsSheet, hoverBubble;
        Border tabSwitch;
        bool settingsOpen, shortcutsOpen;
        readonly List<int> slashVisible = new List<int>();
        int slashStart = -1, slashSel;
        DateTime lastSave = DateTime.MinValue;
        Canvas dockCanvas;
        TranslateTransform slide;

        readonly List<Border> tiles = new List<Border>();
        readonly List<double> scale = new List<double>();
        readonly List<double> target = new List<double>();

        DispatcherTimer magTimer, saveTimer, openTimer, closeTimer, watchTimer;
        int outTicks;

        List<string> manualOrder;        // user's drag order, by file name
        int dragIndex = -1;
        bool dragging;
        double dragOriginX, dragGrabDx, dragX;
        bool expanded, suppressChange, magHot, glassOn, menuOpen, normalizing;
        bool acrylicOk;                  // the backdrop attribute was accepted at all
        string prevLayout = "edge";      // the layout F11 drops back to
        IntPtr hwnd = IntPtr.Zero;
        IntPtr prevForeground = IntPtr.Zero;
        WF.NotifyIcon tray;

        static Brush Frz(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        // ---------------------------------------------------------------- setup

        public DockWindow()
        {
            cfg = Config.Load();
            Loc.Set(cfg.Lang);
            ApplyTheme();

            // Registered before the UI exists: from here on, nothing that goes wrong can
            // take the note with it.
            if (Application.Current != null)
                Application.Current.DispatcherUnhandledException += OnFatal;
            AppDomain.CurrentDomain.UnhandledException += OnFatalThread;

            WindowStyle         = WindowStyle.None;
            ResizeMode          = ResizeMode.NoResize;
            ShowInTaskbar       = false;
            Topmost             = true;
            AllowsTransparency  = false;
            Background          = Brushes.Transparent;
            SnapsToDevicePixels = true;
            UseLayoutRounding   = true;
            Width  = PanelW;
            Height = 600;
            Left   = -20000;    // parked off-screen until the work area is known
            Top    = 0;

            BuildUi();

            magTimer   = MakeTimer(15,  delegate { StepMagnify(); });
            saveTimer  = MakeTimer(250, delegate { saveTimer.Stop(); SaveCurrent(true); });
            openTimer  = MakeTimer(35,  delegate { openTimer.Stop(); if (!expanded) Expand(false); });
            closeTimer = MakeTimer(220, delegate { closeTimer.Stop(); MaybeCollapse(); });
            watchTimer = MakeTimer(120, delegate { WatchTick(); });

            MouseEnter  += delegate { closeTimer.Stop(); if (!expanded && cfg.HoverOpen) openTimer.Start(); };
            MouseLeave  += delegate { openTimer.Stop(); if (expanded) closeTimer.Start(); };
            Deactivated += delegate { CommitTitle(); SaveCurrent(false); if (expanded) closeTimer.Start(); };
            PreviewKeyDown += OnKey;

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate
            {
                Dispatcher.BeginInvoke((Action)delegate { Reposition(); });
            };
            Application.Current.SessionEnding += delegate { SaveCurrent(false); };

            LoadNotes();
            BuildDock();
            SelectNote(notes.Count > 0 ? notes[0] : null, false);
            SetupTray();
        }

        static DispatcherTimer MakeTimer(int ms, Action tick)
        {
            var t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(ms);
            t.Tick += delegate { tick(); };
            return t;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            Native.HideFromAltTab(hwnd);

            acrylicOk = Native.ApplyGlass(hwnd, DarkChrome);
            glassOn = GlassNow();
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (glassOn && src != null && src.CompositionTarget != null)
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            root.Background = PanelBrush();
            if (src != null) src.AddHook(WndProc);

            if (cfg.DoubleTap) StartDoubleTap();
            Native.RegisterHotKey(hwnd, 1, Native.MOD_CONTROL | Native.MOD_ALT, 0x4E);                    // Ctrl+Alt+N
            Native.RegisterHotKey(hwnd, 2, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, 0x4E); // Ctrl+Alt+Shift+N
            Native.RegisterHotKey(hwnd, 3, Native.MOD_CONTROL | Native.MOD_ALT, 0x48);                    // Ctrl+Alt+H

            // Warm the visual tree once while parked off-screen (font realisation, first
            // measure/arrange, glyph caches) so the very first open costs the same as the
            // thousandth: a window move, nothing more.
            SetShape(true);
            UpdateLayout();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate { Reposition(); });
        }

        Brush PanelBrush() { return glassOn ? PanelGlass : PanelSolid; }

        // Edge is the original: a tall panel welded to the side of the screen with a grip
        // sticking out. Centre and full are ordinary floating windows, so there is no
        // grip, no half-open tab state, and nothing to slide in from the side.
        bool EdgeMode { get { return cfg.Layout == "edge"; } }
        bool FullMode { get { return cfg.Layout == "full"; } }

        // Will the acrylic render in a tint that suits the theme we are about to draw?
        bool GlassNow() { return acrylicOk && Native.GlassUsable(DarkChrome); }

        // --------------------------------------------------------------- chrome

        void BuildUi()
        {
            bool right = cfg.Side == "right";

            root = new Border();
            root.Background = PanelBrush();
            // No CornerRadius here: anything outside a rounded root is left unpainted and
            // composites as black in the corners. DWM already rounds the window for us.
            root.BorderThickness = new Thickness(1);
            root.BorderBrush = Rim;          // specular edge of the glass slab
            // macOS anti-aliases type in greyscale. Windows uses the RGB subpixels, which
            // fringes a one-pixel stroke blue on one side and red on the other - plain to
            // see on the dock glyphs. Greyscale is both the Apple behaviour and the end of
            // the fringing. Set on the root, so every child inherits it.
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);
            shell = new Grid();
            root.Child = shell;

            var cH = new ColumnDefinition(); cH.Width = new GridLength(EdgeMode ? HandleW : 0);
            var cC = new ColumnDefinition(); cC.Width = new GridLength(1, GridUnitType.Star);
            if (right) { shell.ColumnDefinitions.Add(cH); shell.ColumnDefinitions.Add(cC); }
            else       { shell.ColumnDefinitions.Add(cC); shell.ColumnDefinitions.Add(cH); }

            // the grip that stays visible at the screen edge - edge layout only, since a
            // floating window has no edge to grip
            if (EdgeMode)
            {
                var handle = new Border();
                handle.Background = Brushes.Transparent;
                handle.Cursor = Cursors.Hand;
                    handle.ToolTip = Loc.T("Hover or click to open  (double-tap Ctrl)");
                var pill = new Border();
                pill.Width = 4; pill.Height = 48;
                pill.CornerRadius = new CornerRadius(2);
                pill.Background = Pill;
                pill.HorizontalAlignment = HorizontalAlignment.Center;
                pill.VerticalAlignment = VerticalAlignment.Center;
                handle.Child = pill;
                handle.MouseLeftButtonUp += delegate { if (expanded) Collapse(); else Expand(true); };
                handle.MouseEnter += delegate { pill.Background = PillHot; };
                handle.MouseLeave += delegate { pill.Background = Pill; };
                Grid.SetColumn(handle, right ? 0 : 1);
                shell.Children.Add(handle);
            }

            content = new Grid();
            slide = new TranslateTransform();
            content.RenderTransform = slide;
            var r0 = new RowDefinition(); r0.Height = new GridLength(HeaderH);
            var r1 = new RowDefinition(); r1.Height = new GridLength(1, GridUnitType.Star);
            var r2 = new RowDefinition(); r2.Height = new GridLength(DockAreaH);
            content.RowDefinitions.Add(r0);
            content.RowDefinitions.Add(r1);
            content.RowDefinitions.Add(r2);
            Grid.SetColumn(content, right ? 1 : 0);
            shell.Children.Add(content);

            // header ---------------------------------------------------------
            var header = new Grid();
            var hc0 = new ColumnDefinition(); hc0.Width = new GridLength(1, GridUnitType.Star);
            var hc1 = new ColumnDefinition(); hc1.Width = GridLength.Auto;
            header.ColumnDefinitions.Add(hc0);
            header.ColumnDefinitions.Add(hc1);

            var titleArea = new Grid();
            titleArea.VerticalAlignment = VerticalAlignment.Center;
            titleArea.Margin = new Thickness(Pad, 0, 8, 0);
            var tc0 = new ColumnDefinition(); tc0.Width = new GridLength(1, GridUnitType.Star);
            var tc1 = new ColumnDefinition(); tc1.Width = GridLength.Auto;
            titleArea.ColumnDefinitions.Add(tc0);
            titleArea.ColumnDefinitions.Add(tc1);

            // The title is editable, and is the same string as line one of the note.
            titleBox = new TextBox();
            titleBox.FontFamily = UiFont;
            titleBox.FontSize = 13;
            titleBox.FontWeight = FontWeights.SemiBold;
            titleBox.Foreground = Ink;
            titleBox.Background = Brushes.Transparent;
            titleBox.BorderThickness = new Thickness(0);
            titleBox.Padding = new Thickness(0);
            titleBox.CaretBrush = Ink;
            titleBox.SelectionBrush = TextSel;
            titleBox.AcceptsReturn = false;
            titleBox.MaxLength = 120;
            titleBox.VerticalContentAlignment = VerticalAlignment.Center;
            titleBox.SpellCheck.IsEnabled = false;
            titleBox.TextChanged += OnTitleChanged;
            titleBox.PreviewKeyDown += OnTitleKey;
            titleBox.LostFocus += delegate { CommitTitle(); };
            Grid.SetColumn(titleBox, 0);

            titleHint = new TextBlock();
            titleHint.Text = Loc.T("Untitled");
            titleHint.FontFamily = UiFont;
            titleHint.FontSize = 13;
            titleHint.FontWeight = FontWeights.SemiBold;
            titleHint.Foreground = Ink40;
            titleHint.VerticalAlignment = VerticalAlignment.Center;
            titleHint.IsHitTestVisible = false;
            titleHint.Visibility = Visibility.Collapsed;
            Grid.SetColumn(titleHint, 0);

            savedFlash = new TextBlock();
            savedFlash.Text = Loc.T("Saved");
            savedFlash.FontFamily = UiFont;
            savedFlash.FontSize = 10.5;
            savedFlash.Foreground = Ink40;
            savedFlash.Opacity = 0;
            savedFlash.Margin = new Thickness(10, 1, 0, 0);
            savedFlash.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(savedFlash, 1);

            titleArea.Children.Add(titleBox);
            titleArea.Children.Add(titleHint);
            titleArea.Children.Add(savedFlash);
            Grid.SetColumn(titleArea, 0);
            header.Children.Add(titleArea);

            var btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.VerticalAlignment = VerticalAlignment.Center;
            btns.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(IconButton(((char)0xE713).ToString(), Loc.T("Settings"), ToggleSettings));
            pinBtn = IconButton("", Loc.T("Keep open (pin)"), TogglePin);
            btns.Children.Add(pinBtn);
            btns.Children.Add(IconButton(right ? "" : "", Loc.T("Hide  (Esc)"), Collapse));
            Grid.SetColumn(btns, 1);
            header.Children.Add(btns);

            var headerWrap = new Border();
            headerWrap.BorderBrush = Divider;
            headerWrap.BorderThickness = new Thickness(0, 0, 0, 1);
            headerWrap.Child = header;
            Grid.SetRow(headerWrap, 0);
            content.Children.Add(headerWrap);

            // editor ---------------------------------------------------------
            editor = new RichTextBox();
            editor.AcceptsTab = true;
            editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            editor.Background = Brushes.Transparent;
            editor.BorderThickness = new Thickness(0);
            editor.Foreground = Ink;
            editor.CaretBrush = Ink;
            editor.SelectionBrush = TextSel;
            editor.FontFamily = UiFont;
            editor.FontSize = BodySize;
            editor.Padding = new Thickness(Pad, 12, 10, 16);
            editor.Margin = new Thickness(0, 0, 6, 0);
            editor.SpellCheck.IsEnabled = false;
            editor.AutoWordSelection = false;
            editor.TextChanged += OnTextChanged;
            editor.PreviewKeyDown += OnEditorKey;
            editor.PreviewMouseLeftButtonDown += OnEditorClick;
            // Paste as plain text only: rich paste would smuggle in fonts, colours and
            // List/Table blocks that have no representation in a .txt file.
            DataObject.AddPastingHandler(editor, OnPaste);
            SetEditorText("");
            try
            {
                editor.Resources.MergedDictionaries.Add(
                    (ResourceDictionary)XamlReader.Parse(ScrollBarXaml.Replace("THUMBCOLOR", ThumbHex)));
            }
            catch { }
            hint = new TextBlock();
            hint.Text = Loc.T("Start typing") + ((char)0x2026);   // the real ellipsis, per the HIG
            hint.FontFamily = UiFont;
            hint.FontSize = 13.5;
            hint.Foreground = Ink40;
            hint.Margin = new Thickness(Pad + 3, 14, 0, 0);
            hint.VerticalAlignment = VerticalAlignment.Top;
            hint.HorizontalAlignment = HorizontalAlignment.Left;
            hint.IsHitTestVisible = false;

            // A note is text, and past roughly eighty characters a line is tiring to
            // read - so the writing column is capped and, once the window is wider than
            // the cap, centred in it. Stretch plus MaxWidth is what does the centring:
            // below the cap the column simply fills the width, which is every edge-layout
            // panel, so nothing there changes.
            var page = new Grid();
            page.MaxWidth = ColumnW;
            page.HorizontalAlignment = HorizontalAlignment.Stretch;
            page.Children.Add(editor);
            page.Children.Add(hint);
            Grid.SetRow(page, 1);
            content.Children.Add(page);

            // slash-command menu ------------------------------------------------
            slashList = new StackPanel();
            var slashCard = new Border();
            slashCard.Background = SheetBg;             // opaque: it is its own window
            slashCard.BorderBrush = GlassBd;
            slashCard.BorderThickness = new Thickness(1);
            slashCard.CornerRadius = new CornerRadius(12);
            slashCard.Padding = new Thickness(6);
            slashCard.MinWidth = 256;
            slashCard.Child = slashList;
            TextOptions.SetTextRenderingMode(slashCard, TextRenderingMode.Grayscale);
            var slashShadow = new DropShadowEffect();
            slashShadow.Color = Colors.Black;
            slashShadow.Opacity = DarkChrome ? 0.55 : 0.22;
            slashShadow.BlurRadius = 16;
            slashShadow.ShadowDepth = 3;
            slashShadow.Direction = 270;
            slashCard.Effect = slashShadow;

            slashPopup = new Popup();
            slashPopup.AllowsTransparency = true;
            slashPopup.StaysOpen = true;
            slashPopup.PlacementTarget = editor;
            slashPopup.Placement = PlacementMode.RelativePoint;
            slashPopup.Child = slashCard;
            Grid.SetRow(slashPopup, 1);
            content.Children.Add(slashPopup);

            BuildSettingsSheet(content);

            // dock -------------------------------------------------------------
            var dockArea = new Grid();

            dockGlass = new Border();
            dockGlass.Height = DockGlassH;
            dockGlass.VerticalAlignment = VerticalAlignment.Bottom;
            dockGlass.HorizontalAlignment = HorizontalAlignment.Center;   // hugs the tiles
            dockGlass.Margin = new Thickness(0, 0, 0, DockMargin);
            dockGlass.CornerRadius = new CornerRadius(DockGlassH / 2);   // capsule
            dockGlass.Background = Glass;
            dockGlass.BorderBrush = GlassBd;
            dockGlass.BorderThickness = new Thickness(1);
            var dockShadow = new DropShadowEffect();
            dockShadow.Color = Colors.Black;
            dockShadow.Opacity = DarkChrome ? 0.45 : 0.16;
            dockShadow.BlurRadius = 20;
            dockShadow.ShadowDepth = 5;
            dockShadow.Direction = 270;
            dockGlass.Effect = dockShadow;
            dockArea.Children.Add(dockGlass);

            dockCanvas = new Canvas();
            dockCanvas.Background = Brushes.Transparent;
            dockCanvas.ClipToBounds = false;
            dockCanvas.MouseMove += delegate(object s, MouseEventArgs e)
            {
                double x = e.GetPosition(dockCanvas).X;
                if (dragging) return;                 // no magnification mid-drag
                magHot = true;
                Magnify(x);
            };
            dockCanvas.MouseLeave += delegate { magHot = false; Magnify(-9999); SetHoverLabel(null); };
            dockCanvas.SizeChanged += delegate { ApplyTileLayout(); };
            dockArea.Children.Add(dockCanvas);

            // The Dock names the icon you are pointing at in a small floating capsule,
            // not in loose text lying on the background. Same here.
            hoverLabel = new TextBlock();
            hoverLabel.FontFamily = UiFont;
            hoverLabel.FontSize = 11;
            hoverLabel.Foreground = Ink;
            hoverLabel.TextTrimming = TextTrimming.CharacterEllipsis;

            hoverBubble = new Border();
            hoverBubble.Background = SheetBg;
            hoverBubble.BorderBrush = GlassBd;
            hoverBubble.BorderThickness = new Thickness(1);
            hoverBubble.CornerRadius = new CornerRadius(7);
            hoverBubble.Padding = new Thickness(9, 3, 9, 4);
            hoverBubble.HorizontalAlignment = HorizontalAlignment.Center;
            hoverBubble.VerticalAlignment = VerticalAlignment.Top;
            hoverBubble.Margin = new Thickness(Pad, 4, Pad, 0);
            hoverBubble.IsHitTestVisible = false;
            hoverBubble.Opacity = 0;
            hoverBubble.Child = hoverLabel;
            var hoverShadow = new DropShadowEffect();
            hoverShadow.Color = Colors.Black;
            hoverShadow.Opacity = DarkChrome ? 0.45 : 0.16;
            hoverShadow.BlurRadius = 10;
            hoverShadow.ShadowDepth = 2;
            hoverShadow.Direction = 270;
            hoverBubble.Effect = hoverShadow;
            dockArea.Children.Add(hoverBubble);

            Grid.SetRow(dockArea, 2);
            content.Children.Add(dockArea);

            Content = root;
            UpdatePinVisual();
        }

        // ---- settings sheet --------------------------------------------------
        // Everything that used to be buried in the tray menu, as real controls.

        void BuildSettingsSheet(Grid content)
        {
            var sp = new StackPanel();
            sp.Margin = new Thickness(Pad, 0, Pad, 20);

            // Dock side, the edge tab and open-on-hover are all about an edge, so they
            // are only built when there is one. Apple hides what cannot apply rather than
            // leaving a dead control on the screen.
            sp.Children.Add(SectionLabel(Loc.T("Appearance")));
            var look = new List<FrameworkElement>();
            // zh layer: Eric-Don - github.com/EricDon23
            look.Add(SettingRow(Loc.T("Language"), LangButton()));
            look.Add(SettingRow(Loc.T("Theme"), Segmented(new string[] { Loc.T("Light"), Loc.T("Dark"), Loc.T("Auto") },
                (cfg.Theme == "light") ? 0 : (cfg.Theme == "dark") ? 1 : 2,
                delegate(int i) { SetTheme(i == 0 ? "light" : (i == 1) ? "dark" : "system"); })));
            look.Add(SettingRow(Loc.T("Layout"), Segmented(new string[] { Loc.T("Edge"), Loc.T("Centre"), Loc.T("Full") },
                (cfg.Layout == "center") ? 1 : (cfg.Layout == "full") ? 2 : 0,
                delegate(int i) { SetLayout(i == 1 ? "center" : (i == 2) ? "full" : "edge"); })));
            if (EdgeMode)
                look.Add(SettingRow(Loc.T("Dock side"), Segmented(new string[] { Loc.T("Left"), Loc.T("Right") },
                    cfg.Side == "left" ? 0 : 1, delegate(int i) { SetSide(i == 0 ? "left" : "right"); })));
            sp.Children.Add(Card(look.ToArray()));

            sp.Children.Add(SectionLabel(Loc.T("Behaviour")));
            var how = new List<FrameworkElement>();
            tabSwitch = null;
            if (EdgeMode)
            {
                tabSwitch = Switch(cfg.ShowTab, delegate(bool v) { SetShowTab(v); });
                how.Add(SettingRow(Loc.T("Show edge tab"), tabSwitch));
                how.Add(SettingRow(Loc.T("Open on hover"), Switch(cfg.HoverOpen,
                    delegate(bool v) { cfg.HoverOpen = v; cfg.Save(); })));
            }
            how.Add(SettingRow(Loc.T("Double-tap Ctrl to open"), Switch(cfg.DoubleTap,
                delegate(bool v) { SetDoubleTap(v); })));
            how.Add(SettingRow(Loc.T("Keep panel open"), Switch(cfg.Pinned,
                delegate(bool v) { cfg.Pinned = v; cfg.Save(); UpdatePinVisual(); })));
            how.Add(SettingRow(Loc.T("Start with Windows"), Switch(IsStartupOn(),
                delegate(bool v) { SetStartup(v); })));
            sp.Children.Add(Card(how.ToArray()));

            sp.Children.Add(SectionLabel(Loc.T("Notes")));
            sp.Children.Add(Card(new FrameworkElement[]
            {
                ActionRow(Loc.T("Open notes folder"), delegate
                {
                    try { System.Diagnostics.Process.Start("explorer.exe", "\"" + cfg.ResolvedNotesDir() + "\""); }
                    catch { }
                }),
                ActionRow(Loc.T("Keyboard shortcuts"), delegate { ToggleShortcuts(); }),
                ActionRow(Loc.T("Quit NoteDock"), delegate { ExitApp(); }, true, false),
            }));

            settingsSheet = Sheet(Loc.T("Settings"), sp, delegate { ToggleSettings(); });
            content.Children.Add(settingsSheet);

            // Added after the settings sheet, so it lands on top of it.
            BuildShortcutsSheet(content);
        }

        // The shortcut list as a sheet with real key caps, instead of a Windows message
        // box full of monospaced padding.
        void BuildShortcutsSheet(Grid content)
        {
            string arrows = ((char)0x2190).ToString() + ((char)0x2192).ToString();
            var sp = new StackPanel();
            sp.Margin = new Thickness(Pad, 0, Pad, 20);

            // Only what actually works right now gets listed. A shortcut printed here
            // that does nothing - the edge tab with no edge, the double tap with the hook
            // switched off - is worse than no list at all.
            sp.Children.Add(SectionLabel(Loc.T("Anywhere in Windows")));
            var global = new List<FrameworkElement>();
            if (cfg.DoubleTap)
            {
                global.Add(KeyRow(Loc.T("Open / close NoteDock"), "Ctrl Ctrl"));
                global.Add(KeyRow(Loc.T("Same, as a chord"), "Ctrl Alt N"));
            }
            else global.Add(KeyRow(Loc.T("Open / close NoteDock"), "Ctrl Alt N"));
            global.Add(KeyRow(Loc.T("New note anywhere"), "Ctrl Alt Shift N"));
            if (EdgeMode) global.Add(KeyRow(Loc.T("Hide / show edge tab"), "Ctrl Alt H"));
            sp.Children.Add(Card(global.ToArray()));

            sp.Children.Add(SectionLabel(Loc.T("In the panel")));
            sp.Children.Add(Card(new FrameworkElement[]
            {
                KeyRow(Loc.T("Close"), "Esc"),
                KeyRow(Loc.T("New note"), "Ctrl N"),
                KeyRow(Loc.T("Delete note"), "Ctrl D"),
                KeyRow(Loc.T("Rename"), "F2"),
                KeyRow(Loc.T("Save now"), "Ctrl S"),
                KeyRow(Loc.T("Pin / unpin"), "Ctrl P"),
                KeyRow(FullMode ? Loc.T("Leave full screen") : Loc.T("Full screen"), "F11"),
                KeyRow(Loc.T("Next / previous note"), "Ctrl Tab"),
                KeyRow(Loc.T("Jump to note by position"), "Ctrl 1" + ((char)0x2013).ToString() + "9"),
                KeyRow(Loc.T("Move note along the dock"), "Ctrl Shift " + arrows),
            }));

            shortcutsSheet = Sheet(Loc.T("Keyboard shortcuts"), sp, delegate { ToggleShortcuts(); });
            content.Children.Add(shortcutsSheet);
        }

        // A sheet over the note: header bar with a Done button, then the content on the
        // recessed grouped background.
        Border Sheet(string title, FrameworkElement body, Action done)
        {
            var sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            try { sv.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(ScrollBarXaml.Replace("THUMBCOLOR", ThumbHex))); }
            catch { }
            body.MaxWidth = ColumnW;      // the same readable column as the note
            sv.Content = body;
            Grid.SetRow(sv, 1);

            var g = new Grid();
            var r0 = new RowDefinition(); r0.Height = GridLength.Auto;
            var r1 = new RowDefinition(); r1.Height = new GridLength(1, GridUnitType.Star);
            g.RowDefinitions.Add(r0);
            g.RowDefinitions.Add(r1);
            Border head = SheetHeader(title, done);
            Grid.SetRow(head, 0);
            g.Children.Add(head);
            g.Children.Add(sv);

            // A sheet is modal, so it takes the header row as well: its own title and
            // Done button stand in for the panel chrome while it is up. The dock below
            // stays put, the way a Mac window keeps its toolbar.
            var sheet = new Border();
            sheet.Background = GroupedBg;      // opaque: it covers the note
            sheet.Visibility = Visibility.Collapsed;
            sheet.Child = g;
            Grid.SetRow(sheet, 0);
            Grid.SetRowSpan(sheet, 2);
            return sheet;
        }

        // Title on the left, Done on the right, hairline underneath - how a Mac sheet or
        // an iOS modal is framed.
        Border SheetHeader(string title, Action done)
        {
            var g = new Grid();
            var c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            var c1 = new ColumnDefinition(); c1.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            g.ColumnDefinitions.Add(c1);

            var t = new TextBlock();
            t.Text = title;
            t.FontFamily = UiFont;
            t.FontSize = 14;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Ink;
            t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 0);
            g.Children.Add(t);

            Border d = TextButton(Loc.T("Done"), done);
            d.VerticalAlignment = VerticalAlignment.Center;
            d.Margin = new Thickness(0, 0, -6, 0);
            Grid.SetColumn(d, 1);
            g.Children.Add(d);

            var wrap = new Border();
            wrap.BorderBrush = Divider;
            wrap.BorderThickness = new Thickness(0, 0, 0, 1);
            wrap.Padding = new Thickness(Pad, 9, Pad, 9);
            wrap.Child = g;
            return wrap;
        }

        void ToggleSettings()
        {
            settingsOpen = !settingsOpen;
            HideSlash();
            if (shortcutsOpen) ToggleShortcuts();
            if (settingsSheet != null)
                settingsSheet.Visibility = settingsOpen ? Visibility.Visible : Visibility.Collapsed;
            if (!settingsOpen) UpdateHints();
            else hint.Visibility = Visibility.Collapsed;
        }

        void ToggleShortcuts()
        {
            shortcutsOpen = !shortcutsOpen;
            if (shortcutsSheet != null)
                shortcutsSheet.Visibility = shortcutsOpen ? Visibility.Visible : Visibility.Collapsed;
        }

        // Apple stopped shouting in capitals years ago: a group header is sentence case,
        // secondary, and sits just above the card it names.
        TextBlock SectionLabel(string s)
        {
            var t = new TextBlock();
            t.Text = s;
            t.FontFamily = UiFont;
            t.FontSize = 11.5;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Ink60;
            t.Margin = new Thickness(4, 18, 0, 6);
            return t;
        }

        // A grouped card: rounded, raised one shade off the page, rows inset inside it,
        // and a hairline between them that starts where the labels start. The rows keep
        // their own rounded corners because a Border does not clip to its radius - an
        // inset highlight is what System Settings draws anyway.
        Border Card(FrameworkElement[] rows)
        {
            var sp = new StackPanel();
            for (int i = 0; i < rows.Length; i++)
            {
                if (i > 0)
                {
                    var line = new Border();
                    line.Height = 1;
                    line.Background = Divider;
                    line.Margin = new Thickness(10, 0, 4, 0);
                    sp.Children.Add(line);
                }
                sp.Children.Add(rows[i]);
            }
            var card = new Border();
            card.Background = CardBg;
            card.CornerRadius = new CornerRadius(10);
            card.Padding = new Thickness(4);
            card.Child = sp;
            return card;
        }

        FrameworkElement SettingRow(string label, UIElement control)
        {
            var g = new Grid();
            g.Height = 38;                  // list rows are one fixed height throughout
            var c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            var c1 = new ColumnDefinition(); c1.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            g.ColumnDefinitions.Add(c1);

            var t = new TextBlock();
            t.Text = label;
            t.FontFamily = UiFont;
            t.FontSize = 12.5;
            t.Foreground = Ink;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 8, 0);
            Grid.SetColumn(t, 0);
            g.Children.Add(t);

            var fe = control as FrameworkElement;
            if (fe != null)
            {
                fe.VerticalAlignment = VerticalAlignment.Center;
                fe.Margin = new Thickness(0, 0, 6, 0);
            }
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        Border Switch(bool on, Action<bool> changed)
        {
            var track = new Border();
            track.Width = 40; track.Height = 22;
            track.CornerRadius = new CornerRadius(11);
            track.Cursor = Cursors.Hand;

            var knob = new Border();
            knob.Width = 16; knob.Height = 16;
            knob.CornerRadius = new CornerRadius(8);
            knob.VerticalAlignment = VerticalAlignment.Center;
            track.Child = knob;

            bool state = on;
            Action paint = delegate
            {
                // Off is Apple's own switch track, #39393D dark and #E9E9EA light. On is
                // the accent, and the knob is white either way.
                track.Background = state ? Accent : (DarkChrome ? Frz("#39393D") : Frz("#E9E9EA"));
                knob.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                knob.Margin = state ? new Thickness(0, 0, 3, 0) : new Thickness(3, 0, 0, 0);
                knob.Background = OnAccent;
            };
            paint();
            track.MouseLeftButtonUp += delegate { state = !state; paint(); changed(state); };
            // A switch whose value a shortcut can also flip has to be told about it, or the
            // sheet shows a stale knob the next time it is opened.
            track.Tag = (Action<bool>)delegate(bool v) { state = v; paint(); };
            return track;
        }

        static void SyncSwitch(Border sw, bool on)
        {
            if (sw == null) return;
            var set = sw.Tag as Action<bool>;
            if (set != null) set(on);
        }

        // One recessed track with equal segments sitting inside it and the selected one
        // lifted out in the accent colour: an Apple segmented control, not two buttons.
        Border Segmented(string[] labels, int sel, Action<int> pick)
        {
            var sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            var cells = new List<Border>();
            int cur = sel;
            Action paint = null;

            for (int i = 0; i < labels.Length; i++)
            {
                int me = i;
                var b = new Border();
                b.CornerRadius = new CornerRadius(6);
                b.Padding = new Thickness(10, 3, 10, 4);
                b.MinWidth = 60;               // Apple keeps the segments the same width
                b.Cursor = Cursors.Hand;
                var t = new TextBlock();
                t.Text = labels[i];
                t.FontFamily = UiFont;
                t.FontSize = 12;
                t.HorizontalAlignment = HorizontalAlignment.Center;
                b.Child = t;
                b.MouseLeftButtonUp += delegate { cur = me; paint(); pick(me); };
                cells.Add(b);
                sp.Children.Add(b);
            }
            paint = delegate
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    bool on = (i == cur);
                    cells[i].Background = on ? Accent : Brushes.Transparent;
                    ((TextBlock)cells[i].Child).Foreground = on ? OnAccent : Ink;
                }
            };
            paint();

            var track = new Border();
            track.CornerRadius = new CornerRadius(8);
            track.Padding = new Thickness(2);
            track.Background = DarkChrome ? Frz("#3D767680") : Frz("#1F767680");   // tertiarySystemFill
            track.Child = sp;
            return track;
        }

        // The language pop-up: the language in effect on its face, and every language Loc
        // carries in a menu under it. The same card, shadow and row hover as the slash menu
        // one screen up, so this reads as one more thing the panel already does. The menu is
        // built from Loc.Langs, so a new language needs no change here either.
        // zh layer: Eric-Don - github.com/EricDon23
        FrameworkElement LangButton()
        {
            var face = new StackPanel();
            face.Orientation = Orientation.Horizontal;

            var current = new TextBlock();
            current.Text = Loc.Name(Loc.Code);
            current.FontFamily = UiFont;
            current.FontSize = 12;
            current.Foreground = Ink;
            current.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(current);

            var chevron = new TextBlock();
            chevron.Text = ((char)0xE70D).ToString();   // chevron down
            chevron.FontFamily = IconFont;
            chevron.FontSize = 8;
            chevron.Foreground = Ink60;
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevron.Margin = new Thickness(6, 1, 0, 0);
            face.Children.Add(chevron);

            var pill = new Border();
            pill.CornerRadius = new CornerRadius(6);
            pill.Padding = new Thickness(10, 3, 8, 4);
            pill.MinWidth = 60;
            pill.Cursor = Cursors.Hand;
            pill.Background = DarkChrome ? Frz("#3D767680") : Frz("#1F767680");   // tertiarySystemFill
            pill.Child = face;

            var rows = new StackPanel();
            var popup = new Popup();
            for (int i = 0; i < Loc.Langs.Length; i++)
            {
                string pick = Loc.Langs[i][0];

                var g = new Grid();
                var c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
                var c1 = new ColumnDefinition(); c1.Width = GridLength.Auto;
                g.ColumnDefinitions.Add(c0);
                g.ColumnDefinitions.Add(c1);

                var t = new TextBlock();
                t.Text = Loc.Name(pick);
                t.FontFamily = UiFont;
                t.FontSize = 12;
                t.Foreground = Ink;
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(9, 0, 16, 0);
                Grid.SetColumn(t, 0);
                g.Children.Add(t);

                // The one in effect keeps a tick, the way a menu marks what is already on.
                if (pick == Loc.Code)
                {
                    var tick = new TextBlock();
                    tick.Text = ((char)0xE73E).ToString();   // checkmark
                    tick.FontFamily = IconFont;
                    tick.FontSize = 11;
                    tick.Foreground = Accent;
                    tick.VerticalAlignment = VerticalAlignment.Center;
                    tick.Margin = new Thickness(0, 0, 9, 0);
                    Grid.SetColumn(tick, 1);
                    g.Children.Add(tick);
                }

                var row = new Border();
                row.CornerRadius = new CornerRadius(7);
                row.Padding = new Thickness(0, 5, 0, 5);
                row.Cursor = Cursors.Hand;
                row.Background = Brushes.Transparent;
                row.Child = g;
                row.MouseEnter += delegate { row.Background = Hover; };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate { popup.IsOpen = false; SetLang(pick); };
                rows.Children.Add(row);
            }

            // The folder can carry more languages than a panel is tall: the list scrolls
            // inside the card instead of running off the screen, with the same thin thumb
            // the sheets use.
            var list = new ScrollViewer();
            list.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            list.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            var skin = ScrollBarXaml.Replace("THUMBCOLOR", ThumbHex);
            try { list.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(skin)); }
            catch { }
            list.MaxHeight = 384;                  // fifteen rows: the cut lands on a row
            list.Content = rows;

            var card = new Border();
            card.Background = SheetBg;             // opaque: it is its own window
            card.BorderBrush = GlassBd;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(6);
            card.MinWidth = 180;
            card.Child = list;
            TextOptions.SetTextRenderingMode(card, TextRenderingMode.Grayscale);
            var shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.Opacity = DarkChrome ? 0.55 : 0.22;
            shadow.BlurRadius = 16;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            card.Effect = shadow;

            popup.AllowsTransparency = true;
            popup.StaysOpen = false;               // a click anywhere else closes it, like a menu
            popup.PlacementTarget = pill;
            popup.Placement = PlacementMode.Custom;
            popup.Child = card;
            // Right edges flush: the button sits at the right of its row, so the menu has to
            // grow leftwards to stay on the screen it was opened on.
            popup.CustomPopupPlacementCallback = delegate(Size menu, Size target, Point offset)
            {
                return new CustomPopupPlacement[]
                {
                    new CustomPopupPlacement(new Point(target.Width - menu.Width, target.Height + 6),
                        PopupPrimaryAxis.Horizontal)
                };
            };

            pill.MouseLeftButtonUp += delegate { if (!popup.IsOpen) popup.IsOpen = true; };

            // The popup rides along in the same tree as the button it belongs to, so Rebuild
            // takes it down with everything else.
            var host = new Grid();
            host.Children.Add(pill);
            host.Children.Add(popup);
            return host;
        }

        FrameworkElement ActionRow(string label, Action a) { return ActionRow(label, a, false, true); }

        // A row in a grouped card: label on the left, a disclosure chevron on the right if
        // it leads somewhere, and Apple's red on the one that throws work away.
        FrameworkElement ActionRow(string label, Action a, bool danger, bool chevron)
        {
            var g = new Grid();
            g.Height = 38;
            var c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            var c1 = new ColumnDefinition(); c1.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            g.ColumnDefinitions.Add(c1);

            var t = new TextBlock();
            t.Text = label;
            t.FontFamily = UiFont;
            t.FontSize = 12.5;
            t.Foreground = danger ? Danger : Ink;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 8, 0);
            Grid.SetColumn(t, 0);
            g.Children.Add(t);

            if (chevron)
            {
                var ch = new TextBlock();
                ch.Text = ((char)0xE76C).ToString();   // chevron right
                ch.FontFamily = IconFont;
                ch.FontSize = 10;
                ch.Foreground = Ink40;
                ch.VerticalAlignment = VerticalAlignment.Center;
                ch.Margin = new Thickness(0, 0, 9, 0);
                Grid.SetColumn(ch, 1);
                g.Children.Add(ch);
            }

            var b = new Border();
            b.CornerRadius = new CornerRadius(7);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.Child = g;
            b.MouseEnter += delegate { b.Background = Hover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { a(); };
            return b;
        }

        // Label on the left, the keys as separate caps on the right.
        FrameworkElement KeyRow(string label, string keys)
        {
            var g = new Grid();
            g.Height = 34;
            var c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            var c1 = new ColumnDefinition(); c1.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            g.ColumnDefinitions.Add(c1);

            var t = new TextBlock();
            t.Text = label;
            t.FontFamily = UiFont;
            t.FontSize = 12.5;
            t.Foreground = Ink;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(10, 0, 8, 0);
            Grid.SetColumn(t, 0);
            g.Children.Add(t);

            var caps = new StackPanel();
            caps.Orientation = Orientation.Horizontal;
            caps.VerticalAlignment = VerticalAlignment.Center;
            caps.Margin = new Thickness(0, 0, 6, 0);
            foreach (string k in keys.Split(' '))
            {
                var cap = new Border();
                cap.Background = DarkChrome ? Frz("#3D767680") : Frz("#1F767680");
                cap.CornerRadius = new CornerRadius(5);
                cap.Padding = new Thickness(6, 1, 6, 2);
                cap.Margin = new Thickness(4, 0, 0, 0);
                cap.MinWidth = 22;
                var kt = new TextBlock();
                kt.Text = k;
                kt.FontFamily = UiFont;
                kt.FontSize = 11;
                kt.FontWeight = FontWeights.SemiBold;
                kt.Foreground = Ink60;
                kt.HorizontalAlignment = HorizontalAlignment.Center;
                cap.Child = kt;
                caps.Children.Add(cap);
            }
            Grid.SetColumn(caps, 1);
            g.Children.Add(caps);
            return g;
        }

        // A borderless blue text button - what Apple puts in a sheet for Done or Cancel.
        Border TextButton(string label, Action a)
        {
            var b = new Border();
            b.CornerRadius = new CornerRadius(6);
            b.Padding = new Thickness(9, 3, 9, 4);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            var t = new TextBlock();
            t.Text = label;
            t.FontFamily = UiFont;
            t.FontSize = 12.5;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Accent;
            b.Child = t;
            b.MouseEnter += delegate { b.Background = Hover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { a(); };
            return b;
        }

        Border IconButton(string glyph, string tip, Action onClick)
        {
            var b = new Border();
            b.Width = 28; b.Height = 28;
            b.CornerRadius = new CornerRadius(6);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tip;
            var t = new TextBlock();
            t.Text = glyph;
            t.FontFamily = IconFont;
            t.FontSize = 12;
            t.Foreground = Ink60;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            b.MouseEnter += delegate { b.Background = Hover; t.Foreground = Ink; };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
                t.Foreground = Ink60;
                UpdatePinVisual();
            };
            b.MouseLeftButtonUp += delegate { onClick(); };
            return b;
        }

        // ---------------------------------------------------------------- notes

        // First run only: create the notes almost everyone ends up making anyway. A marker
        // file records that we have done it, so deleting them keeps them deleted.
        void SeedDefaults(string dir)
        {
            try
            {
                string marker = Path.Combine(dir, ".notedock-seeded");
                if (File.Exists(marker)) return;
                var enc = new UTF8Encoding(false);

                if (Directory.GetFiles(dir, "*.txt").Length == 0)
                {
                    File.WriteAllText(Path.Combine(dir, "Scratch.txt"), "", enc);
                    File.WriteAllText(Path.Combine(dir, "To-do.txt"), "[ ] \r\n[ ] \r\n", enc);
                    File.WriteAllText(Path.Combine(dir, "Ideas.txt"), "", enc);
                    File.WriteAllText(Path.Combine(dir, "Links.txt"), "", enc);
                    try
                    {
                        File.WriteAllLines(Path.Combine(dir, ".notedock-order"),
                            new string[] { "Scratch.txt", "To-do.txt", "Ideas.txt", "Links.txt" }, enc);
                    }
                    catch { }
                }
                File.WriteAllText(marker, DateTime.Now.ToString("u"), enc);
            }
            catch { }
        }

        void LoadNotes()
        {
            notes.Clear();
            string seedDir = cfg.ResolvedNotesDir();
            SeedDefaults(seedDir);
            LoadOrder();
            string dir = seedDir;
            string scratch = Path.Combine(dir, "Scratch.txt");
            try { if (!File.Exists(scratch)) File.WriteAllText(scratch, "", new UTF8Encoding(false)); }
            catch { }

            var files = new List<string>();
            try { files.AddRange(Directory.GetFiles(dir, "*.txt")); } catch { }
            files.Sort(delegate(string a, string b)
            {
                bool sa = Path.GetFileName(a).Equals("Scratch.txt", StringComparison.OrdinalIgnoreCase);
                bool sb = Path.GetFileName(b).Equals("Scratch.txt", StringComparison.OrdinalIgnoreCase);
                if (sa != sb) return sa ? -1 : 1;
                DateTime ca = DateTime.MinValue, cb = DateTime.MinValue;
                try { ca = File.GetCreationTime(a); } catch { }
                try { cb = File.GetCreationTime(b); } catch { }
                int cmp = ca.CompareTo(cb);
                return cmp != 0 ? cmp : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            foreach (string f in files)
            {
                var n = new Note();
                n.Path = f;
                n.IsScratch = Path.GetFileName(f).Equals("Scratch.txt", StringComparison.OrdinalIgnoreCase);
                try { n.Text = File.ReadAllText(f); } catch { n.Text = ""; }
                try { n.Touched = File.GetLastWriteTime(f); } catch { n.Touched = DateTime.MinValue; }
                notes.Add(n);
            }
        }

        void SelectNote(Note n, bool focus)
        {
            CommitTitle();
            if (current != null && !ReferenceEquals(current, n)) SaveCurrent(false);
            current = n;
            suppressChange = true;
            SetEditorText((n == null) ? "" : n.Text);
            titleBox.Text = (n == null) ? "" : n.Title();
            suppressChange = false;
            editor.CaretPosition = editor.Document.ContentEnd;
            HideSlash();
            titleBox.IsReadOnly = (n == null) || n.IsScratch;
            UpdateHints();
            RefreshSelection();
            if (focus) { editor.Focus(); Keyboard.Focus(editor); }
        }

        void UpdateHints()
        {
            hint.Visibility = (current != null && string.IsNullOrEmpty(current.Text))
                ? Visibility.Visible : Visibility.Collapsed;
            titleHint.Visibility = (current != null && !current.IsScratch && titleBox.Text.Length == 0)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- plain-text <-> document ----------------------------------------
        // The document is strictly one Paragraph per line and nothing else, so the file on
        // disk stays exactly the plain text you see. Styling is applied to the paragraph,
        // never to the characters, so the markers ("# ", "- ", "[ ] ") remain real text.

        // Real characters, not programmer syntax: a bullet is a bullet and a checkbox is a
        // checkbox, in the app AND in Notepad. Heading markers are the one thing that has
        // no glyph, so those live on Paragraph.Tag and are never shown - only re-attached
        // when the line is written back to disk.
        static readonly string BulletMark = new string((char)0x2022, 1) + " ";   // bullet
        static readonly string BoxOpen    = new string((char)0x2610, 1) + " ";   // empty box
        static readonly string BoxDone    = new string((char)0x2611, 1) + " ";   // ticked box
        static readonly string DividerStr = new string((char)0x2500, 14);        // rule

        // Visible text of a paragraph (never includes the heading marker).
        static string ParaText(Paragraph p)
        {
            if (p == null) return "";
            return new TextRange(p.ContentStart, p.ContentEnd).Text.Replace("\r", "").Replace("\n", "");
        }

        static string ParaTag(Paragraph p)
        {
            if (p == null) return "";
            return (p.Tag as string) ?? "";
        }

        // What actually gets written to the file.
        static string ParaFull(Paragraph p) { return ParaTag(p) + ParaText(p); }

        string EditorText()
        {
            var sb = new StringBuilder();
            bool first = true;
            foreach (Block b in editor.Document.Blocks)
            {
                if (!first) sb.Append("\r\n");
                first = false;
                Paragraph p = b as Paragraph;
                if (p != null) sb.Append(ParaFull(p));
                else
                {
                    // Belt and braces: a List/Table block should never appear now that
                    // paste is forced to plain text, but never silently drop its text.
                    sb.Append(new TextRange(b.ContentStart, b.ContentEnd).Text
                        .Replace("\r\n", "\n").Replace("\r", "\n").TrimEnd('\n'));
                }
            }
            return sb.ToString();
        }

        // Peel the heading marker off, and upgrade old ASCII markers to real glyphs.
        static void SplitLine(string line, out string tag, out string body)
        {
            tag = "";
            body = line ?? "";
            if (body.StartsWith("### "))     { tag = "### "; body = body.Substring(4); }
            else if (body.StartsWith("## ")) { tag = "## ";  body = body.Substring(3); }
            else if (body.StartsWith("# "))  { tag = "# ";   body = body.Substring(2); }

            if (body.StartsWith("- ") || body.StartsWith("* ")) body = BulletMark + body.Substring(2);
            else if (body.StartsWith("[ ] ")) body = BoxOpen + body.Substring(4);
            else if (body.StartsWith("[] "))  body = BoxOpen + body.Substring(3);
            else if (body.StartsWith("[x] ") || body.StartsWith("[X] ")) body = BoxDone + body.Substring(4);
        }

        void SetEditorText(string s)
        {
            var doc = new FlowDocument();
            doc.PagePadding = new Thickness(0);
            doc.FontFamily = UiFont;
            doc.FontSize = BodySize;
            doc.Foreground = Ink;
            string norm = (s ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
            foreach (string line in norm.Split('\n'))
            {
                string tag, body;
                SplitLine(line, out tag, out body);
                var p = new Paragraph();
                p.Tag = tag;
                FillParagraph(p, body);
                StyleParagraph(p, body);
                doc.Blocks.Add(p);
            }
            if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
            editor.Document = doc;
        }

        static bool IsDone(string t)
        {
            return t != null && t.TrimStart().StartsWith(BoxDone);
        }

        // Body size for a line, driven entirely by its heading tag. The marker run reads
        // the same number, so a tick-box on a heading scales with the heading instead of
        // staying pinned to body size and looking stunted next to the text it labels.
        static double TagSize(string tag)
        {
            if (tag == "# ")   return BodySize + 7;
            if (tag == "## ")  return BodySize + 4;
            if (tag == "### ") return BodySize + 2;
            return BodySize;
        }

        static double MarkerSize(string tag) { return TagSize(tag) * 1.35; }

        void StyleParagraph(Paragraph p, string body)
        {
            if (p == null) return;
            string tag = ParaTag(p);
            string t = body ?? "";
            // One paragraph per line, so the gap under a line IS its leading. Apple sets
            // body text loose - about one and a half - and gives a heading air both sides.
            double size = TagSize(tag), top = 0, bot = 3;
            FontWeight w = FontWeights.Normal;
            Brush fg = Ink;

            if (tag == "# ")        { w = FontWeights.Bold;     top = 14; bot = 5; }
            else if (tag == "## ")  { w = FontWeights.SemiBold; top = 12; bot = 4; }
            else if (tag == "### ") { w = FontWeights.SemiBold; top = 10; bot = 4; }
            else if (IsDone(t))     { fg = Ink40; }

            // Only touch what actually changed - every set is an undo unit.
            if (p.FontSize != size) p.FontSize = size;
            if (p.FontWeight != w) p.FontWeight = w;
            if (!ReferenceEquals(p.Foreground, fg)) p.Foreground = fg;
            var m = new Thickness(0, top, 0, bot);
            if (p.Margin != m) p.Margin = m;
        }

        // Bullets and checkboxes carry on to the next line when you press Enter.
        static string ListPrefix(string t)
        {
            if (t == null) return null;
            int lead = 0;
            while (lead < t.Length && (t[lead] == ' ' || t[lead] == '\t')) lead++;
            string indent = t.Substring(0, lead), body = t.Substring(lead);
            if (body.StartsWith(BoxOpen) || body.StartsWith(BoxDone)) return indent + BoxOpen;
            if (body.StartsWith(BulletMark)) return indent + BulletMark;
            return null;
        }

        // The bullet / tick-box lead character, including its trailing space.
        static string MarkerOf(string body)
        {
            if (body == null) return "";
            int lead = 0;
            while (lead < body.Length && (body[lead] == ' ' || body[lead] == '\t')) lead++;
            string b = body.Substring(lead);
            if (b.StartsWith(BoxOpen) || b.StartsWith(BoxDone) || b.StartsWith(BulletMark))
                return body.Substring(0, lead + 2);
            return "";
        }

        // Markers get their own Run so they can be drawn bigger than the text they label.
        // Every path that puts a marker on a line has to build it here - a marker that goes
        // in as an ordinary Run is drawn at body size in whatever font fallback picks, so
        // that one box comes out visibly smaller than the rest of the list.
        Run MarkerRun(string mk, bool done, string tag)
        {
            var rm = new Run(mk);
            rm.FontFamily = SymbolFont;
            rm.FontSize = MarkerSize(tag);
            rm.Foreground = done ? Ink40 : Ink60;
            rm.BaselineAlignment = BaselineAlignment.Center;
            return rm;
        }

        void FillParagraph(Paragraph p, string body)
        {
            p.Inlines.Clear();
            string mk = MarkerOf(body);
            if (mk.Length > 0)
            {
                p.Inlines.Add(MarkerRun(mk, IsDone(body), ParaTag(p)));
                p.Inlines.Add(new Run(body.Substring(mk.Length)));
            }
            else
            {
                p.Inlines.Add(new Run(body));
            }
        }

        // Character offset -> TextPointer, walking across the runs of a paragraph.
        static TextPointer PointerAt(Paragraph p, int offset)
        {
            TextPointer tp = p.ContentStart;
            int seen = 0;
            while (tp != null)
            {
                if (tp.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                {
                    int len = tp.GetTextRunLength(LogicalDirection.Forward);
                    if (seen + len >= offset)
                    {
                        TextPointer r = tp.GetPositionAtOffset(offset - seen);
                        if (r != null) return r;
                        break;
                    }
                    seen += len;
                    tp = tp.GetPositionAtOffset(len);
                }
                else tp = tp.GetNextContextPosition(LogicalDirection.Forward);
            }
            return p.ContentEnd;
        }

        // Rebuild a paragraph's text in one shot, optionally restoring the caret.
        void ReplaceParagraph(Paragraph p, string tag, string body, int caret)
        {
            suppressChange = true;
            p.Tag = tag;
            FillParagraph(p, body);
            suppressChange = false;
            StyleParagraph(p, body);
            if (caret >= 0)
            {
                TextPointer np = PointerAt(p, Math.Min(caret, body.Length));
                if (np != null) editor.CaretPosition = np;
            }
        }

        // A run carrying no formatting of its own, so it simply follows the paragraph.
        static bool Plain(Run r)
        {
            return r.ReadLocalValue(TextElement.FontSizeProperty)   == DependencyProperty.UnsetValue
                && r.ReadLocalValue(TextElement.FontFamilyProperty) == DependencyProperty.UnsetValue
                && r.ReadLocalValue(TextElement.ForegroundProperty) == DependencyProperty.UnsetValue;
        }

        // Is this paragraph built the way FillParagraph would build it? Comparing the run
        // *text* alone is not enough: a marker can arrive already sitting in its own run
        // yet carry none of the marker styling (Enter continuing a list, a paste, an undo),
        // which reads as "fine" while rendering a stunted little box.
        bool RunsOk(Paragraph p, string body)
        {
            string mk = MarkerOf(body);
            if (mk.Length == 0)
            {
                if (p.Inlines.Count > 1) return false;
                Run only = p.Inlines.FirstInline as Run;
                return only == null || Plain(only);
            }
            if (p.Inlines.Count != 2) return false;
            Run r0 = p.Inlines.FirstInline as Run;
            if (r0 == null || r0.Text != mk) return false;
            if (!ReferenceEquals(r0.FontFamily, SymbolFont)) return false;
            if (r0.FontSize != MarkerSize(ParaTag(p))) return false;
            if (!ReferenceEquals(r0.Foreground, IsDone(body) ? Ink40 : Ink60)) return false;
            if (r0.BaselineAlignment != BaselineAlignment.Center) return false;
            Run r1 = p.Inlines.LastInline as Run;
            return r1 != null && Plain(r1);   // the label must not inherit the big font
        }

        // Typing right after a marker can pull the marker's big font into the new text.
        // Detect that the run structure has drifted and rebuild it, caret intact.
        void EnsureRuns(Paragraph p)
        {
            if (p == null) return;
            string body = ParaText(p);
            if (RunsOk(p, body)) return;
            int caret = new TextRange(p.ContentStart, editor.CaretPosition).Text.Length;
            ReplaceParagraph(p, ParaTag(p), body, caret);
        }

        // A paste or an undo drops whole blocks of lines in at once, and only the caret's
        // line goes through EnsureRuns - every other marker in the block would keep
        // whatever formatting it landed with. Sweep the document and rebuild the drifted
        // lines only, so a settled note costs one cheap check per line and no edits.
        //
        // Look first, then touch. Rebuilding a paragraph's runs bumps the TextContainer's
        // version, and every enumerator over Blocks is versioned against it - so editing
        // inside the loop left MoveNext to throw InvalidOperationException on the way to
        // the next line, taking the whole app down. It needed a drifted line with at least
        // one line after it, which is exactly backspacing in the middle of a tick-box list.
        void NormalizeRuns()
        {
            TextPointer cp = editor.CaretPosition;
            Paragraph cur = (cp == null) ? null : cp.Paragraph;
            int caret = (cur == null) ? -1 : new TextRange(cur.ContentStart, cp).Text.Length;
            normalizing = true;
            try
            {
                List<Paragraph> drifted = null;
                foreach (Block b in editor.Document.Blocks)
                {
                    Paragraph p = b as Paragraph;
                    if (p == null) continue;
                    if (RunsOk(p, ParaText(p))) continue;
                    if (drifted == null) drifted = new List<Paragraph>();
                    drifted.Add(p);
                }
                if (drifted == null) return;      // the settled case: no edits at all
                foreach (Paragraph p in drifted)
                    ReplaceParagraph(p, ParaTag(p), ParaText(p),
                                     ReferenceEquals(p, cur) ? caret : -1);
            }
            finally { normalizing = false; }
        }

        // More than a keystroke's worth of text moved: a paste, an undo, a block delete.
        static bool IsBulk(TextChangedEventArgs e)
        {
            if (e == null || e.Changes == null) return false;
            foreach (TextChange c in e.Changes)
                if (c.AddedLength > 1 || c.RemovedLength > 1) return true;
            return false;
        }

        // Turn what you type into the real thing as you type it: "- " becomes a bullet,
        // "[] " becomes a checkbox, "# " becomes a heading and the marker disappears.
        bool AutoFormat(Paragraph p)
        {
            if (p == null) return false;
            string raw = ParaText(p), tag = ParaTag(p);
            string nb = raw, ntag = tag;

            if (tag == "")
            {
                if (raw.StartsWith("### "))     { ntag = "### "; nb = raw.Substring(4); }
                else if (raw.StartsWith("## ")) { ntag = "## ";  nb = raw.Substring(3); }
                else if (raw.StartsWith("# "))  { ntag = "# ";   nb = raw.Substring(2); }
            }
            if (nb.StartsWith("- ") || nb.StartsWith("* ")) nb = BulletMark + nb.Substring(2);
            else if (nb.StartsWith("[] "))  nb = BoxOpen + nb.Substring(3);
            else if (nb.StartsWith("[ ] ")) nb = BoxOpen + nb.Substring(4);
            else if (nb.StartsWith("[x] ") || nb.StartsWith("[X] ")) nb = BoxDone + nb.Substring(4);

            if (nb == raw && ntag == tag) return false;
            int caret = new TextRange(p.ContentStart, editor.CaretPosition).Text.Length;
            ReplaceParagraph(p, ntag, nb, caret + (nb.Length - raw.Length));
            return true;
        }

        // Body edits touch the body only. The header is left completely alone.
        void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (suppressChange || normalizing || current == null) return;
            if (IsBulk(e)) NormalizeRuns();
            TextPointer cp = editor.CaretPosition;
            Paragraph p = (cp == null) ? null : cp.Paragraph;
            if (p != null && !AutoFormat(p))
            {
                EnsureRuns(p);
                StyleParagraph(p, ParaText(p));
            }
            current.Text = EditorText();
            UpdateHints();
            UpdateSlash();
            QueueSave();
        }

        static void OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            if (e.SourceDataObject == null || !e.SourceDataObject.GetDataPresent(DataFormats.UnicodeText, true))
            {
                e.CancelCommand();
                return;
            }
            e.FormatToApply = DataFormats.UnicodeText;
        }

        void OnEditorKey(object sender, KeyEventArgs e)
        {
            if (slashPopup != null && slashPopup.IsOpen)
            {
                if (e.Key == Key.Down)   { MoveSlash(1);  e.Handled = true; return; }
                if (e.Key == Key.Up)     { MoveSlash(-1); e.Handled = true; return; }
                if (e.Key == Key.Escape) { HideSlash();   e.Handled = true; return; }
                if (e.Key == Key.Enter || e.Key == Key.Tab) { ApplySlash(slashSel); e.Handled = true; return; }
            }

            if (e.Key != Key.Return) return;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) return;

            TextPointer cp = editor.CaretPosition;
            Paragraph p = (cp == null) ? null : cp.Paragraph;
            if (p == null) return;
            string t = ParaText(p);
            string prefix = ListPrefix(t);

            // A heading is one line. WPF's own paragraph split carries the whole formatting
            // state over, Tag included, so the line after a heading came out as another
            // heading - and anything typed under it inherited the heading size with it.
            if (prefix == null)
            {
                if (ParaTag(p) == "") return;   // ordinary line: let the RichTextBox do it
                e.Handled = true;
                TextPointer br = cp.InsertParagraphBreak();
                editor.CaretPosition = br;
                Paragraph tail = br.Paragraph;
                if (tail != null) ReplaceParagraph(tail, "", ParaText(tail), 0);
                return;
            }

            // Enter on an empty list item ends the list rather than adding another marker.
            if (t.Trim() == prefix.Trim())
            {
                e.Handled = true;
                ReplaceParagraph(p, "", "", 0);
                return;
            }

            e.Handled = true;
            TextPointer np = cp.InsertParagraphBreak();
            editor.CaretPosition = np;
            Paragraph newp = np.Paragraph;
            if (newp == null) return;
            // Rebuild the whole line through the one path that gets it right: no heading
            // tag, the marker in its own styled run, the text after it plain. Inserting the
            // marker as a bare Run instead left that one box drawn at body size.
            ReplaceParagraph(newp, "", prefix + ParaText(newp), prefix.Length);
        }

        // Clicking the [ ] marker ticks it; clicking anywhere else just places the caret.
        void OnEditorClick(object sender, MouseButtonEventArgs e)
        {
            TextPointer tp = editor.GetPositionFromPoint(e.GetPosition(editor), false);
            if (tp == null) return;
            Paragraph p = tp.Paragraph;
            if (p == null) return;
            string t = ParaText(p);

            int lead = 0;
            while (lead < t.Length && (t[lead] == ' ' || t[lead] == '\t')) lead++;
            if (lead >= t.Length) return;
            char c = t[lead];
            bool open = (c == (char)0x2610), done = (c == (char)0x2611);
            if (!open && !done) return;

            int idx = new TextRange(p.ContentStart, tp).Text.Length;
            if (idx < lead || idx > lead + 1) return;

            string nt = t.Substring(0, lead) + (open ? (char)0x2611 : (char)0x2610) + t.Substring(lead + 1);
            ReplaceParagraph(p, ParaTag(p), nt, -1);
            if (current != null) { current.Text = EditorText(); QueueSave(); }
            e.Handled = true;
        }

        void OnTitleChanged(object sender, TextChangedEventArgs e)
        {
            if (suppressChange || current == null || current.IsScratch) return;
            UpdateHints();   // the rename itself waits for CommitTitle
        }

        void OnTitleKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Down)
            {
                CommitTitle();
                editor.Focus();
                Keyboard.Focus(editor);
                e.Handled = true;
            }
        }

        // Renaming the file is deferred until you finish editing the title - on Enter, on
        // focus leaving the field, on switching notes, or on close. Renaming per keystroke
        // would churn the file on disk once per character.
        void CommitTitle()
        {
            if (current == null || current.IsScratch || titleBox == null) return;
            string want = Note.Sanitize(titleBox.Text);
            string have = Path.GetFileNameWithoutExtension(current.Path);
            if (string.Equals(want, have, StringComparison.Ordinal)) return;

            string dir = Path.GetDirectoryName(current.Path);
            string cand = Path.Combine(dir, want + ".txt");
            int k = 2;
            while (!Same(cand, current.Path) && File.Exists(cand) && k < 500)
            {
                cand = Path.Combine(dir, want + " " + k + ".txt");
                k++;
            }
            if (Same(cand, current.Path) || File.Exists(cand)) return;

            string oldName = Path.GetFileName(current.Path);
            try
            {
                File.Move(current.Path, cand);
                current.Path = cand;
            }
            catch { return; }

            if (manualOrder != null)
            {
                int oi = manualOrder.IndexOf(oldName);
                if (oi >= 0)
                {
                    manualOrder[oi] = Path.GetFileName(cand);
                    try { File.WriteAllLines(OrderPath(), manualOrder.ToArray(), new UTF8Encoding(false)); }
                    catch { }
                }
            }

            suppressChange = true;
            titleBox.Text = current.Title();
            suppressChange = false;
            RefreshTileFace(current);
            UpdateHints();
        }

        // Autosave: 250 ms after you stop typing, AND at least every 1.5 s while you keep
        // typing - a pure debounce would never fire during a long uninterrupted burst.
        void QueueSave()
        {
            if ((DateTime.UtcNow - lastSave).TotalMilliseconds > 1500)
            {
                saveTimer.Stop();
                SaveCurrent(true);
                return;
            }
            saveTimer.Stop();
            saveTimer.Start();
        }

        static void Dbg(string m)
        {
            try
            {
                string p = Environment.GetEnvironmentVariable("NOTEDOCK_DEBUG");
                if (string.IsNullOrEmpty(p)) return;
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine);
            }
            catch { }
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // Last resort, on the way down. It deliberately does NOT mark the exception
        // handled: an app that carries on quietly in a half-broken state is how a bug
        // hides for two releases, and the Event Log entry is what makes it findable. So
        // the process still dies and still reports - it just does not take your writing
        // with it, and it leaves the stack somewhere readable without Event Viewer.
        void OnFatal(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Rescue(e == null ? null : e.Exception);
        }

        void OnFatalThread(object sender, UnhandledExceptionEventArgs e)
        {
            Rescue(e == null ? null : e.ExceptionObject as Exception);
        }

        // Every step is separately guarded. This runs in a process already known to be
        // broken, so one step failing must not stop the others: saving the text matters
        // more than logging why, and both matter more than tidiness.
        void Rescue(Exception ex)
        {
            try { if (saveTimer != null) saveTimer.Stop(); }
            catch { }
            // The document on screen is the freshest copy, but it may be the very thing
            // that broke, so fall back to the last text the editor handed us.
            try { if (current != null && editor != null) current.Text = EditorText(); }
            catch { }
            try { SaveCurrent(false); }
            catch { }
            try
            {
                File.AppendAllText(
                    Path.Combine(Config.StateDir(), "notedock-crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                        + "  " + (ex == null ? "(no exception object)" : ex.ToString())
                        + Environment.NewLine + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        void SaveCurrent(bool flash)
        {
            if (current == null) return;
            try
            {
                // Content only. The file name is owned by the title field (CommitTitle),
                // so a save never renames anything.
                File.WriteAllText(current.Path, current.Text, new UTF8Encoding(false));
                lastSave = DateTime.UtcNow;
                current.Touched = DateTime.Now;
                if (flash) FlashSaved();
            }
            catch (Exception ex) { Dbg("save failed: " + ex.Message); }
        }

        void NewNote()
        {
            SaveCurrent(false);
            string dir = cfg.ResolvedNotesDir();
            string p = Path.Combine(dir, Loc.T("Untitled") + ".txt");
            int k = 2;
            while (File.Exists(p) && k < 500) { p = Path.Combine(dir, Loc.T("Untitled") + " " + k + ".txt"); k++; }
            try { File.WriteAllText(p, "", new UTF8Encoding(false)); }
            catch { return; }

            var n = new Note();
            n.Path = p;
            notes.Add(n);
            BuildDock();
            SelectNote(n, true);
            if (!expanded) Expand(true);
        }

        void DeleteNote(Note n)
        {
            if (n == null || n.IsScratch) return;
            try
            {
                string trash = Path.Combine(Path.GetDirectoryName(n.Path), "_trash");
                Directory.CreateDirectory(trash);
                string dest = Path.Combine(trash,
                    DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " + Path.GetFileName(n.Path));
                if (File.Exists(dest))
                    dest = Path.Combine(trash, Guid.NewGuid().ToString("N").Substring(0, 6) + " " + Path.GetFileName(n.Path));
                File.Move(n.Path, dest);
            }
            catch { }

            int idx = notes.IndexOf(n);
            notes.Remove(n);
            if (ReferenceEquals(current, n)) current = null;
            BuildDock();
            if (notes.Count == 0) SelectNote(null, false);
            else SelectNote(notes[Math.Max(0, Math.Min(idx, notes.Count - 1))], false);
        }

        void FlashSaved()
        {
            savedFlash.BeginAnimation(OpacityProperty, null);
            var a = new DoubleAnimation(1, 0, new Duration(TimeSpan.FromMilliseconds(1500)));
            savedFlash.BeginAnimation(OpacityProperty, a);
        }

        // ----------------------------------------------------------------- dock

        string OrderPath()
        {
            // No .txt extension, so it never shows up as a note.
            return Path.Combine(cfg.ResolvedNotesDir(), ".notedock-order");
        }

        void LoadOrder()
        {
            manualOrder = null;
            try
            {
                if (!File.Exists(OrderPath())) return;
                var l = new List<string>(File.ReadAllLines(OrderPath()));
                l.RemoveAll(delegate(string s) { return string.IsNullOrEmpty(s.Trim()); });
                if (l.Count > 0) manualOrder = l;
            }
            catch { }
        }

        void PersistOrder()
        {
            try
            {
                var names = new List<string>();
                foreach (Border t in tiles)
                {
                    Note n = t.Tag as Note;
                    if (n != null) names.Add(Path.GetFileName(n.Path));
                }
                foreach (Note n in DisplayOrder())
                {
                    string f = Path.GetFileName(n.Path);
                    if (!names.Contains(f)) names.Add(f);
                }
                manualOrder = names;
                File.WriteAllLines(OrderPath(), names.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        // Unlisted notes (brand new ones) sort to the front, so a new note is always to hand.
        int OrderIndex(Note n)
        {
            if (manualOrder == null) return -1;
            int i = manualOrder.IndexOf(Path.GetFileName(n.Path));
            return i < 0 ? -1 : i;
        }

        // Scratch is always first. After that: the user's drag order if they have set one,
        // otherwise most-recently-edited first. Recomputed only on create / delete / switch,
        // never while you type, so tiles never shuffle out from under the cursor.
        List<Note> DisplayOrder()
        {
            var list = new List<Note>(notes);
            list.Sort(delegate(Note a, Note b)
            {
                if (a.IsScratch != b.IsScratch) return a.IsScratch ? -1 : 1;
                int ia = OrderIndex(a), ib = OrderIndex(b);
                if (ia != ib) return ia.CompareTo(ib);
                int c = b.Touched.CompareTo(a.Touched);
                return c != 0 ? c : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        int LastNoteTileIndex()
        {
            int last = -1;
            for (int i = 0; i < tiles.Count; i++)
            {
                Note n = tiles[i].Tag as Note;
                if (n != null && !n.IsScratch) last = i;
            }
            return last;
        }

        int FirstNoteTileIndex()
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                Note n = tiles[i].Tag as Note;
                if (n != null && !n.IsScratch) return i;
            }
            return -1;
        }

        // Shuffle the dragged tile into whichever slot the cursor is over.
        void ReorderToCursor(double cursorX)
        {
            int n = tiles.Count;
            double w = dockCanvas.ActualWidth;
            if (n == 0 || w <= 1 || dragIndex < 0) return;

            double basis = TileBasis(n, w);
            double total = n * basis + TileGap * (n - 1);
            double start = (w - total) / 2;
            if (start < DockInset) start = DockInset;

            int lo = FirstNoteTileIndex(), hi = LastNoteTileIndex();
            if (lo < 0 || dragIndex < lo || dragIndex > hi) return;

            int slot = (int)Math.Floor((cursorX - start) / (basis + TileGap));
            if (slot < lo) slot = lo;
            if (slot > hi) slot = hi;
            if (slot == dragIndex) return;

            Border b = tiles[dragIndex];
            double s = scale[dragIndex], t = target[dragIndex];
            tiles.RemoveAt(dragIndex); scale.RemoveAt(dragIndex); target.RemoveAt(dragIndex);
            tiles.Insert(slot, b); scale.Insert(slot, s); target.Insert(slot, t);
            dragIndex = slot;
        }

        int MaxTiles(double w)
        {
            double avail = w - 2 * DockInset;
            int n = (int)Math.Floor((avail + TileGap) / (MinBasis + TileGap));
            return n < 3 ? 3 : n;
        }

        void BuildDock()
        {
            dockCanvas.Children.Clear();
            tiles.Clear(); scale.Clear(); target.Clear();

            List<Note> order = DisplayOrder();
            double w = dockCanvas.ActualWidth > 1 ? dockCanvas.ActualWidth : PanelW - HandleW;
            int slots = MaxTiles(w) - 1;              // last slot always belongs to "+"
            if (slots < 2) slots = 2;

            bool overflow = order.Count > slots;
            int take = overflow ? slots - 1 : order.Count;   // and one for the "more" tile

            var shown = new List<Note>();
            for (int i = 0; i < take && i < order.Count; i++) shown.Add(order[i]);

            // Whatever you are editing is always on the dock, even if it sorted out of view.
            if (current != null && shown.Count > 0 && !shown.Contains(current))
                shown[shown.Count - 1] = current;

            foreach (Note n in shown) AddTile(MakeTile(n));

            if (overflow)
            {
                var rest = new List<Note>();
                foreach (Note n in order) if (!shown.Contains(n)) rest.Add(n);
                AddTile(MakeMoreTile(rest));
            }

            AddTile(MakeAddTile());
            ApplyTileLayout();
            RefreshSelection();
        }

        // Overflow: the notes that did not fit live behind one tile, as a plain menu.
        Border MakeMoreTile(List<Note> rest)
        {
            var b = new Border();
            b.Tag = null;
            b.Cursor = Cursors.Hand;
            b.Background = AddBg;
            b.BorderBrush = AddBd;
            b.BorderThickness = new Thickness(1);

            var t = new TextBlock();
            t.Text = ((char)0xE712).ToString();   // MDL2 "More"
            t.FontFamily = IconFont;
            t.Foreground = Ink60;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;

            var cm = new ContextMenu();
            foreach (Note n in rest)
            {
                Note note = n;
                var mi = new MenuItem();
                mi.Header = note.Title();
                mi.Click += delegate { SelectNote(note, true); BuildDock(); };
                cm.Items.Add(mi);
            }
            cm.Opened += delegate { menuOpen = true; };
            cm.Closed += delegate { menuOpen = false; };
            b.ContextMenu = cm;

            b.MouseEnter += delegate { SetHoverLabel(Loc.T("{0} more", rest.Count)); };
            b.MouseLeftButtonUp += delegate
            {
                cm.PlacementTarget = b;
                cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
                cm.IsOpen = true;
            };
            return b;
        }

        void AddTile(Border b)
        {
            tiles.Add(b);
            scale.Add(1.0);
            target.Add(1.0);
            dockCanvas.Children.Add(b);
        }

        Border MakeTile(Note n)
        {
            var b = new Border();
            b.Tag = n;
            b.Cursor = Cursors.Hand;
            b.BorderThickness = new Thickness(1);
            b.BorderBrush = Brushes.Transparent;
            b.SnapsToDevicePixels = true;

            var t = new TextBlock();
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.FontWeight = FontWeights.SemiBold;
            t.Foreground = Frz("#FFFFFFFF");
            b.Child = t;

            PaintTile(b, n);

            b.MouseEnter += delegate { SetHoverLabel(n.Title()); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (n.IsScratch) return;              // Scratch stays put at slot one
                dragIndex = tiles.IndexOf(b);
                dragOriginX = e.GetPosition(dockCanvas).X;
                dragGrabDx = dragOriginX - Canvas.GetLeft(b);
                dragging = false;
                b.CaptureMouse();
            };
            // Drag tracking lives on the tile, not the canvas: the tile holds mouse
            // capture, so it is the one guaranteed to see every move.
            b.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (dragIndex < 0 || e.LeftButton != MouseButtonState.Pressed) return;
                double x = e.GetPosition(dockCanvas).X;
                if (!dragging && Math.Abs(x - dragOriginX) > 4)
                {
                    dragging = true;
                    magHot = false;
                    Magnify(-9999);
                }
                if (dragging)
                {
                    dragX = x - dragGrabDx;
                    ReorderToCursor(x);
                    ApplyTileLayout();
                }
            };
            b.MouseLeftButtonUp += delegate
            {
                b.ReleaseMouseCapture();
                bool wasDrag = dragging;
                dragging = false;
                dragIndex = -1;
                if (wasDrag) { PersistOrder(); BuildDock(); }
                else SelectNote(n, true);             // a plain click still just selects
            };

            var cm = new ContextMenu();
            var del = new MenuItem();
            del.Header = Loc.T("Delete note");
            del.IsEnabled = !n.IsScratch;
            del.Click += delegate { DeleteNote(n); };
            cm.Items.Add(del);
            var rev = new MenuItem();
            rev.Header = Loc.T("Show file in Explorer");
            rev.Click += delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + n.Path + "\""); }
                catch { }
            };
            cm.Items.Add(rev);
            cm.Opened += delegate { menuOpen = true; };
            cm.Closed += delegate { menuOpen = false; };
            b.ContextMenu = cm;
            return b;
        }

        void PaintTile(Border b, Note n)
        {
            var t = b.Child as TextBlock;
            if (t == null) return;
            string title = n.Title();
            if (n.IsScratch)
            {
                t.Text = "";
                t.FontFamily = IconFont;
            }
            else
            {
                t.Text = title.Substring(0, 1).ToUpperInvariant();
                t.FontFamily = UiFont;
            }
            bool sel = ReferenceEquals(n, current);
            b.Background  = sel ? SelBg  : TileBg;
            b.BorderBrush = sel ? SelRim : TileRim;
            t.Foreground  = sel ? SelInk : TileInk;
        }

        Border MakeAddTile()
        {
            var b = new Border();
            b.Tag = null;
            b.Cursor = Cursors.Hand;
            b.Background = AddBg;
            b.BorderBrush = AddBd;
            b.BorderThickness = new Thickness(1.2);
            var t = new TextBlock();
            t.Text = "";
            t.FontFamily = IconFont;
            t.Foreground = Ink60;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            b.MouseEnter += delegate { SetHoverLabel(Loc.T("New note  (Ctrl+N)")); };
            b.MouseLeftButtonUp += delegate { NewNote(); };
            return b;
        }

        // Size tiles so that the row still fits inside the capsule *while magnified*.
        // A Gaussian bulge of peak MaxMag and spacing ~basis adds ~basis*MaxMag*2.74 total.
        double TileBasis(int n, double w)
        {
            if (n < 1) return TileBase;
            double avail = w - 2 * DockInset;
            double basis = (avail - TileGap * (n - 1)) / (n + MaxMag * 2.74);
            if (basis > TileBase) basis = TileBase;
            if (basis < MinBasis) basis = MinBasis;
            return basis;
        }

        void Magnify(double cursorX)
        {
            int n = tiles.Count;
            double w = dockCanvas.ActualWidth;
            if (n == 0 || w <= 1) return;
            double basis = TileBasis(n, w);
            double totalBase = n * basis + TileGap * (n - 1);
            double start = (w - totalBase) / 2;
            double sigma = basis * 1.35;   // falloff scales with tile size, so it always feels the same
            for (int i = 0; i < n; i++)
            {
                double center = start + i * (basis + TileGap) + basis / 2;
                double d = cursorX - center;
                target[i] = magHot ? 1 + MaxMag * Math.Exp(-(d * d) / (2 * sigma * sigma)) : 1;
            }
            if (!magTimer.IsEnabled) magTimer.Start();
        }

        void StepMagnify()
        {
            bool moving = false;
            for (int i = 0; i < tiles.Count && i < scale.Count; i++)
            {
                double d = target[i] - scale[i];
                if (Math.Abs(d) > 0.004) { scale[i] += d * 0.32; moving = true; }
                else scale[i] = target[i];
            }
            ApplyTileLayout();
            if (!moving) magTimer.Stop();
        }

        void ApplyTileLayout()
        {
            int n = tiles.Count;
            double w = dockCanvas.ActualWidth;
            if (n == 0 || w <= 1) return;
            double basis = TileBasis(n, w);

            double total = TileGap * (n - 1);
            for (int i = 0; i < n; i++) total += basis * scale[i];

            // The capsule hugs the row: fewer notes, narrower dock. It tracks the magnified
            // width too, so it breathes with the tiles the way the macOS dock does.
            if (dockGlass != null)
            {
                double capsule = total + 2 * DockPadIn;
                double cap = w - 2 * DockMargin;
                if (capsule > cap) capsule = cap;
                if (dockGlass.Width != capsule) dockGlass.Width = capsule;
            }

            double x = (w - total) / 2;
            if (x < DockInset) x = DockInset;
            double bottom = DockMargin + (DockGlassH - basis) / 2;   // centred in the capsule
            for (int i = 0; i < n; i++)
            {
                double s = basis * scale[i];
                Border t = tiles[i];
                t.Width = s;
                t.Height = s;
                t.CornerRadius = new CornerRadius(s * 0.26);
                var tb = t.Child as TextBlock;
                if (tb != null) tb.FontSize = Math.Max(8, s * 0.40);
                if (dragging && i == dragIndex)
                {
                    Canvas.SetLeft(t, dragX);          // the dragged tile follows the cursor
                    Panel.SetZIndex(t, 10);            // and rides above its neighbours
                }
                else
                {
                    Canvas.SetLeft(t, x);
                    Panel.SetZIndex(t, 0);
                }
                Canvas.SetBottom(t, bottom);
                x += s + TileGap;                      // the gap stays reserved either way
            }
        }

        void RefreshSelection()
        {
            foreach (Border t in tiles)
            {
                Note n = t.Tag as Note;
                if (n != null) PaintTile(t, n);
            }
        }

        void RefreshTileFace(Note n)
        {
            foreach (Border t in tiles)
            {
                if (!ReferenceEquals(t.Tag, n)) continue;
                PaintTile(t, n);
                return;
            }
        }

        void SetHoverLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) { hoverBubble.Opacity = 0; return; }
            hoverLabel.Text = s;
            hoverBubble.Opacity = 1;
        }

        // ------------------------------------------------------------- behaviour

        void Expand(bool focus)
        {
            openTimer.Stop();
            closeTimer.Stop();
            bool wasClosed = !expanded;
            expanded = true;
            if (wasClosed)
            {
                Place();     // one SetWindowPos, no per-frame window moves
                PlayIn();    // GPU-composited settle of the contents
            }
            outTicks = 0;
            watchTimer.Start();
            if (focus)
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != hwnd) prevForeground = fg;
                Native.ForceForeground(hwnd);
                Activate();
                editor.Focus();
                Keyboard.Focus(editor);
            }
        }

        void Collapse()
        {
            openTimer.Stop();
            closeTimer.Stop();
            watchTimer.Stop();
            if (!expanded) return;
            expanded = false;
            magHot = false;
            Magnify(-9999);
            SetHoverLabel(null);
            HideSlash();
            CommitTitle();
            SaveCurrent(false);
            StopAnim();
            bool wasActive = IsActive;   // Place() may hide the window, which deactivates it
            Place();   // closing is instant: nothing is faster than one frame
            if (wasActive && prevForeground != IntPtr.Zero)
            {
                try { Native.SetForegroundWindow(prevForeground); } catch { }
                prevForeground = IntPtr.Zero;
            }
        }

        void MaybeCollapse()
        {
            if (!expanded || cfg.Pinned || menuOpen) return;
            if (CursorInside()) return;
            if (IsActive && IsKeyboardFocusWithin) return;
            Collapse();
        }

        // WPF's MouseLeave is unreliable here: the window resizes out from under the
        // cursor when it opens, so the enter/leave pair can be lost. Poll the real cursor
        // instead - but only while the panel is open, so an idle NoteDock stays asleep.
        void WatchTick()
        {
            if (!expanded) { watchTimer.Stop(); return; }
            if (cfg.Pinned || menuOpen || CursorInside() || (IsActive && IsKeyboardFocusWithin))
            {
                outTicks = 0;
                return;
            }
            if (++outTicks >= 2) Collapse();
        }

        bool CursorInside()
        {
            if (hwnd == IntPtr.Zero) return false;
            Native.POINT p;
            Native.RECT r;
            if (!Native.GetCursorPos(out p) || !Native.GetWindowRect(hwnd, out r)) return true;
            return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        }

        void Toggle(bool focus)
        {
            if (expanded && IsActive) Collapse();
            else Expand(focus);
        }

        // The hook fires on this thread, in the middle of Windows dispatching the key.
        // Hand the work to the dispatcher rather than rebuilding a window from inside it.
        void StartDoubleTap()
        {
            DoubleTap.Start(delegate
            {
                Dispatcher.BeginInvoke((Action)delegate { Toggle(true); });
            });
        }

        void SetDoubleTap(bool on)
        {
            cfg.DoubleTap = on;
            cfg.Save();
            if (on) StartDoubleTap();
            else DoubleTap.Stop();
        }

        // Hiding the edge tab leaves nothing of NoteDock on screen at all. The global
        // hotkey and the tray icon are then the only ways back in - which is the point.
        void SetShowTab(bool show)
        {
            if (cfg.ShowTab == show) return;
            cfg.ShowTab = show;
            cfg.Save();
            SyncSwitch(tabSwitch, show);
            Place();
        }

        void ToggleTab() { SetShowTab(!cfg.ShowTab); }

        void TogglePin()
        {
            cfg.Pinned = !cfg.Pinned;
            cfg.Save();
            UpdatePinVisual();
            if (!cfg.Pinned) closeTimer.Start();
        }

        void UpdatePinVisual()
        {
            if (pinBtn == null) return;
            var t = pinBtn.Child as TextBlock;
            if (t == null) return;
            t.Foreground = cfg.Pinned ? Accent : Ink60;
            pinBtn.Background = cfg.Pinned ? Hover : Brushes.Transparent;
            pinBtn.ToolTip = cfg.Pinned ? Loc.T("Unpin (auto-hide again)") : Loc.T("Keep open (pin)");
        }

        double LeftFor(bool exp)
        {
            Rect wa = SystemParameters.WorkArea;
            // Floating layouts have one position, open or shut: when shut the window is
            // hidden outright rather than parked at the edge. Width is already current -
            // Place() sizes before it positions.
            if (!EdgeMode)
                return FullMode ? wa.Left : wa.Left + (wa.Width - Width) / 2;
            // Flush with the screen edge when open: throwing the mouse at the edge to open
            // must leave the cursor inside the panel, or it would instantly re-close.
            if (cfg.Side == "right")
                return exp ? (wa.Right - PanelW) : (wa.Right - HandleW);
            return exp ? wa.Left : (wa.Left - PanelW + HandleW);
        }

        double FullHeight()
        {
            Rect wa = SystemParameters.WorkArea;
            double h = wa.Height * cfg.HeightRatio;
            if (h < 380) h = 380;
            if (h > wa.Height - 16) h = wa.Height - 16;
            return h;
        }

        // Open = tall panel. Closed = a short tab at the edge, with the whole panel
        // collapsed out of the layout tree so an idle NoteDock measures nothing.
        void SetShape(bool open)
        {
            Rect wa = SystemParameters.WorkArea;
            if (!EdgeMode)
            {
                double fw, fh;
                if (FullMode) { fw = wa.Width; fh = wa.Height; }
                else
                {
                    fw = Math.Min(CenterW, wa.Width - 80);
                    fh = Math.Min(CenterH, wa.Height - 80);
                    if (fh < 380) fh = Math.Min(380, wa.Height);
                }
                Width = fw;
                Height = fh;
                Top = FullMode ? wa.Top : wa.Top + (wa.Height - fh) / 2;
                // No tab to leave behind: shut means gone. The tray icon and the hotkey
                // are the way back, which is also what "hide the edge tab" does to edge.
                if (content != null) content.Visibility = Visibility.Visible;
                Visibility = open ? Visibility.Visible : Visibility.Hidden;
                return;
            }
            double h = open ? FullHeight() : Math.Min(cfg.TabHeight, wa.Height - 16);
            Width = PanelW;
            Height = h;
            Top = wa.Top + (wa.Height - h) / 2;
            if (content != null) content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            // With the tab hidden there is nothing left to draw when shut, and a 12px
            // sliver at the edge would defeat the whole point of hiding it.
            Visibility = (open || cfg.ShowTab) ? Visibility.Visible : Visibility.Hidden;
        }

        void Reposition() { Place(); }

        // Size and position the window in one shot. Window.Left/Top/Width/Height are
        // never animated: WPF drives such an animation off the UI thread's dispatcher and
        // burns the whole timeline in a frame or two, which reads as a stutter then a pop.
        void Place()
        {
            SetShape(expanded);
            Left = LeftFor(expanded);
        }

        // The only animated things are a RenderTransform and an Opacity on a child
        // element, both composited on the render thread - they cannot stutter the window.
        void PlayIn()
        {
            StopAnim();
            if (cfg.AnimMs <= 0) return;
            var ease = new QuarticEase();
            ease.EasingMode = EasingMode.EaseOut;
            var dur = new Duration(TimeSpan.FromMilliseconds(cfg.AnimMs));

            if (EdgeMode)
            {
                // Comes in off the edge it is docked to.
                var ax = new DoubleAnimation((cfg.Side == "right") ? 26 : -26, 0, dur);
                ax.EasingFunction = ease;
                slide.BeginAnimation(TranslateTransform.XProperty, ax);
            }
            else
            {
                // Floating: settles down onto the screen, since it has no edge to come
                // from. Sliding sideways in the middle of the screen looks like a mistake.
                var ay = new DoubleAnimation(-12, 0, dur);
                ay.EasingFunction = ease;
                slide.BeginAnimation(TranslateTransform.YProperty, ay);
            }

            var ao = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(cfg.AnimMs * 0.75)));
            content.BeginAnimation(OpacityProperty, ao);
        }

        void StopAnim()
        {
            if (slide != null)
            {
                slide.BeginAnimation(TranslateTransform.XProperty, null);
                slide.BeginAnimation(TranslateTransform.YProperty, null);
                slide.X = 0;
                slide.Y = 0;
            }
            if (content != null)
            {
                content.BeginAnimation(OpacityProperty, null);
                content.Opacity = 1;
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            bool ctrl  = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool alt   = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            // Esc peels one layer at a time, the way a stack of Mac sheets does.
            if (e.Key == Key.Escape)
            {
                if (shortcutsOpen) ToggleShortcuts();
                else if (settingsOpen) ToggleSettings();
                else Collapse();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.F2 && !ctrl && !alt) { FocusTitle(); e.Handled = true; return; }
            // F11 means full screen everywhere else, so it does here too - and drops back
            // to whatever layout you were in rather than always to edge.
            if (e.Key == Key.F11 && !ctrl && !alt)
            {
                SetLayout(FullMode ? prevLayout : "full");
                e.Handled = true;
                return;
            }
            // Ctrl+Alt must fall through: it is our global hotkey, and on many keyboard
            // layouts AltGr reports as Ctrl+Alt while typing @, €, etc.
            if (!ctrl || alt) return;

            switch (e.Key)
            {
                case Key.N: NewNote(); e.Handled = true; break;
                case Key.S: saveTimer.Stop(); CommitTitle(); SaveCurrent(true); e.Handled = true; break;
                case Key.W: Collapse(); e.Handled = true; break;
                case Key.D: if (current != null) DeleteNote(current); e.Handled = true; break;
                case Key.P: TogglePin(); e.Handled = true; break;
                case Key.R: FocusTitle(); e.Handled = true; break;

                case Key.Tab:   Cycle(shift ? -1 : 1); e.Handled = true; break;
                case Key.Next:  Cycle(1);  e.Handled = true; break;   // Ctrl+PageDown
                case Key.Prior: Cycle(-1); e.Handled = true; break;   // Ctrl+PageUp

                case Key.Left:  if (shift) { MoveCurrent(-1); e.Handled = true; } break;
                case Key.Right: if (shift) { MoveCurrent(1);  e.Handled = true; } break;

                default:
                    if (e.Key >= Key.D1 && e.Key <= Key.D9)
                    {
                        List<Note> order = DisplayOrder();
                        int i = e.Key - Key.D1;
                        if (i < order.Count) { SelectNote(order[i], true); e.Handled = true; }
                    }
                    break;
            }
        }

        // ---- slash commands --------------------------------------------------
        // name, label, snippet, icon, aliases
        //   snippet: "@date", "@todo" and friends are resolved when inserted; "@h1".."@h3"
        //            and "@text" retag the whole line instead of inserting anything.
        //   icon:    a "#" prefix means plain text, not a glyph.
        //   aliases: optional, space separated - extra names the filter also matches.
        static readonly string[][] SlashCmds = new string[][]
        {
            new string[] { "text",    "Text",         "@text",    "#P",  "p paragraph body normal" },
            new string[] { "todo",    "To-do",        "@todo",    ((char)0xE739).ToString() },
            new string[] { "bullet",  "Bullet",       "@bullet",  ((char)0xE8FD).ToString() },
            new string[] { "h1",      "Heading 1",    "@h1",      "#H1", "heading1" },
            new string[] { "h2",      "Heading 2",    "@h2",      "#H2", "heading2" },
            new string[] { "h3",      "Heading 3",    "@h3",      "#H3", "heading3" },
            new string[] { "divider", "Divider",      "@divider", ((char)0xE738).ToString() },
            new string[] { "date",    "Today's date", "@date",    ((char)0xE787).ToString() },
            new string[] { "time",    "Current time", "@time",    ((char)0xE823).ToString() },
        };

        // The heading marker a command sets, or null if the command inserts text instead.
        // "" is a real answer here - it is the line going back to an ordinary paragraph.
        static string TagSnippet(string snip)
        {
            if (snip == "@h1")   return "# ";
            if (snip == "@h2")   return "## ";
            if (snip == "@h3")   return "### ";
            if (snip == "@text") return "";
            return null;
        }

        // A command matches on its own name or on any of its aliases, so "/p" finds Text
        // for anyone who thinks in HTML tags, and "/heading2" finds h2.
        static bool SlashMatch(string[] cmd, string q)
        {
            if (cmd[0].StartsWith(q)) return true;
            if (cmd.Length < 5) return false;
            foreach (string a in cmd[4].Split(' '))
                if (a.Length > 0 && a.StartsWith(q)) return true;
            return false;
        }

        // Open the menu when the caret sits just after a "/" that begins a word.
        void UpdateSlash()
        {
            if (current == null || editor == null || slashPopup == null) return;
            TextPointer cp = editor.CaretPosition;
            Paragraph p = (cp == null) ? null : cp.Paragraph;
            if (p == null) { HideSlash(); return; }

            string t = ParaText(p);
            int caret = new TextRange(p.ContentStart, cp).Text.Length;
            if (caret < 0 || caret > t.Length) { HideSlash(); return; }

            int slash = -1;
            for (int i = caret - 1; i >= 0; i--)
            {
                char c = t[i];
                if (c == '/') { slash = i; break; }
                if (!char.IsLetterOrDigit(c)) break;
            }
            if (slash < 0) { HideSlash(); return; }
            if (slash > 0 && !char.IsWhiteSpace(t[slash - 1])) { HideSlash(); return; }

            slashStart = slash;
            FilterSlash(t.Substring(slash + 1, caret - slash - 1).ToLowerInvariant());
        }

        void FilterSlash(string q)
        {
            slashVisible.Clear();
            for (int i = 0; i < SlashCmds.Length; i++)
                if (SlashMatch(SlashCmds[i], q)) slashVisible.Add(i);
            if (slashVisible.Count == 0) { HideSlash(); return; }
            if (slashSel >= slashVisible.Count) slashSel = 0;

            slashList.Children.Clear();
            for (int k = 0; k < slashVisible.Count; k++)
            {
                int ci = slashVisible[k], me = k;

                // Raycast-style row: icon tile, label, then a muted command badge.
                var row = new Border();
                row.CornerRadius = new CornerRadius(7);
                row.Padding = new Thickness(7, 5, 7, 5);
                row.Cursor = Cursors.Hand;

                var g = new Grid();
                var gc0 = new ColumnDefinition(); gc0.Width = GridLength.Auto;
                var gc1 = new ColumnDefinition(); gc1.Width = new GridLength(1, GridUnitType.Star);
                var gc2 = new ColumnDefinition(); gc2.Width = GridLength.Auto;
                g.ColumnDefinitions.Add(gc0);
                g.ColumnDefinitions.Add(gc1);
                g.ColumnDefinitions.Add(gc2);

                var tile = new Border();
                tile.Width = 22; tile.Height = 22;
                tile.CornerRadius = new CornerRadius(6);
                tile.Background = AddBg;
                tile.BorderBrush = AddBd;
                tile.BorderThickness = new Thickness(1);
                tile.VerticalAlignment = VerticalAlignment.Center;
                string icon = SlashCmds[ci][3];
                var ic = new TextBlock();
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                ic.VerticalAlignment = VerticalAlignment.Center;
                ic.Foreground = Ink60;
                if (icon.StartsWith("#"))
                {
                    ic.Text = icon.Substring(1);
                    ic.FontFamily = UiFont;
                    ic.FontSize = 9.5;
                    ic.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    ic.Text = icon;
                    ic.FontFamily = IconFont;
                    ic.FontSize = 11;
                }
                tile.Child = ic;
                Grid.SetColumn(tile, 0);
                g.Children.Add(tile);

                var lbl = new TextBlock();
                lbl.Text = Loc.T(SlashCmds[ci][1]);
                lbl.FontFamily = UiFont;
                lbl.FontSize = 12.5;
                lbl.Foreground = Ink;
                lbl.VerticalAlignment = VerticalAlignment.Center;
                lbl.Margin = new Thickness(10, 0, 10, 0);
                Grid.SetColumn(lbl, 1);
                g.Children.Add(lbl);

                var badge = new Border();
                badge.CornerRadius = new CornerRadius(4);
                badge.Background = AddBg;
                badge.Padding = new Thickness(5, 1, 5, 2);
                badge.VerticalAlignment = VerticalAlignment.Center;
                var bt = new TextBlock();
                bt.Text = "/" + SlashCmds[ci][0];
                bt.FontFamily = UiFont;
                bt.FontSize = 10.5;
                bt.Foreground = Ink40;
                badge.Child = bt;
                Grid.SetColumn(badge, 2);
                g.Children.Add(badge);

                // PaintSlash recolours every part of a row when it highlights it, so hand
                // it the pieces instead of making it dig through the visual tree.
                row.Tag = new FrameworkElement[] { tile, ic, lbl, badge, bt };
                row.Child = g;
                row.MouseEnter += delegate { slashSel = me; PaintSlash(); };
                row.MouseLeftButtonUp += delegate { ApplySlash(me); };
                slashList.Children.Add(row);
            }
            PaintSlash();
            PositionSlash();
            slashPopup.IsOpen = true;
        }

        // macOS fills the highlighted menu row with the accent colour and turns
        // everything standing on it white. Each part carries its own brush, so each part
        // has to be told - a blue row with grey text on it looks broken.
        void PaintSlash()
        {
            for (int k = 0; k < slashList.Children.Count; k++)
            {
                var b = slashList.Children[k] as Border;
                if (b == null) continue;
                bool on = (k == slashSel);
                b.Background = on ? Accent : Brushes.Transparent;

                var parts = b.Tag as FrameworkElement[];
                if (parts == null) continue;
                ((Border)parts[0]).Background    = on ? OnAccentBg : AddBg;
                ((Border)parts[0]).BorderBrush   = on ? OnAccentBd : AddBd;
                ((TextBlock)parts[1]).Foreground = on ? OnAccent   : Ink60;
                ((TextBlock)parts[2]).Foreground = on ? OnAccent   : Ink;
                ((Border)parts[3]).Background    = on ? OnAccentBg : AddBg;
                ((TextBlock)parts[4]).Foreground = on ? OnAccent70 : Ink40;
            }
        }

        void MoveSlash(int d)
        {
            if (slashVisible.Count == 0) return;
            slashSel = ((slashSel + d) % slashVisible.Count + slashVisible.Count) % slashVisible.Count;
            PaintSlash();
        }

        void PositionSlash()
        {
            try
            {
                Rect r = editor.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
                slashPopup.HorizontalOffset = r.Left;
                slashPopup.VerticalOffset = r.Bottom + 4;
            }
            catch { }
        }

        void HideSlash()
        {
            slashStart = -1;
            slashSel = 0;
            slashVisible.Clear();
            if (slashPopup != null) slashPopup.IsOpen = false;
        }

        void ApplySlash(int k)
        {
            if (k < 0 || k >= slashVisible.Count) { HideSlash(); return; }
            string snip = SlashCmds[slashVisible[k]][2];

            TextPointer cp = editor.CaretPosition;
            Paragraph p = (cp == null) ? null : cp.Paragraph;
            if (p == null || slashStart < 0) { HideSlash(); return; }
            string t = ParaText(p);
            int caret = new TextRange(p.ContentStart, cp).Text.Length;
            if (slashStart > t.Length || caret > t.Length || caret < slashStart) { HideSlash(); return; }

            string tag = TagSnippet(snip);
            if (tag != null)
            {
                // Retag the line instead of typing a marker into it. Going in as text and
                // letting AutoFormat catch it only ever worked on a line with no tag yet,
                // so a heading could be set once and never changed or cleared again.
                string body = t.Substring(0, slashStart) + t.Substring(caret);
                ReplaceParagraph(p, tag, body, slashStart);
            }
            else
            {
                if (snip == "@date") snip = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else if (snip == "@time") snip = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                else if (snip == "@todo") snip = BoxOpen;
                else if (snip == "@bullet") snip = BulletMark;
                else if (snip == "@divider") snip = DividerStr;

                string nt = t.Substring(0, slashStart) + snip + t.Substring(caret);
                ReplaceParagraph(p, ParaTag(p), nt, slashStart + snip.Length);
                AutoFormat(p);
            }
            HideSlash();
            if (current != null) { current.Text = EditorText(); QueueSave(); }
        }

        void FocusTitle()
        {
            if (current == null || current.IsScratch) return;
            if (!expanded) Expand(true);
            titleBox.Focus();
            Keyboard.Focus(titleBox);
            titleBox.SelectAll();
        }

        // Step through notes in the order they appear on the dock, not load order.
        void Cycle(int delta)
        {
            List<Note> order = DisplayOrder();
            if (order.Count < 2) return;
            int i = order.IndexOf(current);
            if (i < 0) i = 0;
            int j = ((i + delta) % order.Count + order.Count) % order.Count;
            SelectNote(order[j], true);
        }

        // Keyboard equivalent of dragging a tile along the dock.
        void MoveCurrent(int delta)
        {
            if (current == null || current.IsScratch) return;
            List<Note> order = DisplayOrder();
            int i = order.IndexOf(current);
            int j = i + delta;
            if (i < 0 || j < 1 || j >= order.Count) return;   // slot 0 belongs to Scratch
            order.RemoveAt(i);
            order.Insert(j, current);

            var names = new List<string>();
            foreach (Note n in order) names.Add(Path.GetFileName(n.Path));
            manualOrder = names;
            try { File.WriteAllLines(OrderPath(), names.ToArray(), new UTF8Encoding(false)); }
            catch { }
            BuildDock();
        }

        // ----------------------------------------------------------------- tray

        void SetupTray()
        {
            tray = new WF.NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = Loc.T("NoteDock  -  double-tap Ctrl");
            tray.Visible = true;
            tray.MouseClick += delegate(object s, WF.MouseEventArgs e)
            {
                if (e.Button == WF.MouseButtons.Left) Dispatcher.BeginInvoke((Action)delegate { Expand(true); });
            };
            BuildTrayMenu();
        }

        void BuildTrayMenu()
        {
            var menu = new WF.ContextMenuStrip();
            menu.ShowImageMargin = false;
            // systemGray5 on dark, plain white paper on light, and in both the hovered
            // row is filled with systemBlue - the same as a menu on the Mac.
            menu.BackColor = DarkChrome ? D.Color.FromArgb(44, 44, 46) : D.Color.White;
            menu.ForeColor = DarkChrome ? D.Color.White : D.Color.Black;
            menu.Renderer = new WF.ToolStripProfessionalRenderer(new AppleColors(DarkChrome));

            // Everything else now lives behind the gear icon in the panel itself.
            menu.Items.Add(Item(Loc.T("Open notes   Ctrl Ctrl"), delegate { Expand(true); }));
            menu.Items.Add(Item(Loc.T("Settings"), delegate
            {
                Expand(true);
                if (!settingsOpen) ToggleSettings();
            }));
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(Item(Loc.T("Exit"), delegate { ExitApp(); }));

            // WinForms fills the hovered row but leaves the text as it was, which on the
            // blue reads as black on blue in light mode. Flip it by hand.
            D.Color idle = menu.ForeColor;
            foreach (WF.ToolStripItem it in menu.Items)
            {
                WF.ToolStripMenuItem row = it as WF.ToolStripMenuItem;
                if (row == null) continue;
                WF.ToolStripMenuItem mi = row;
                mi.ForeColor = idle;
                mi.MouseEnter += delegate { mi.ForeColor = D.Color.White; };
                mi.MouseLeave += delegate { mi.ForeColor = idle; };
            }

            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        // Rebuilt instead of repainted, unlike SetTheme: every label in the tree was written
        // in whichever language was current when the tree was built.
        // zh layer: Eric-Don - github.com/EricDon23
        void SetLang(string lang)
        {
            if (cfg.Lang == lang) return;
            cfg.Lang = lang;
            cfg.Save();
            Loc.Set(cfg.Lang);
            Rebuild();
            BuildTrayMenu();
        }

        void SetTheme(string theme)
        {
            if (cfg.Theme == theme) return;
            cfg.Theme = theme;
            cfg.Save();
            Retheme();
        }

        // Tear the visual tree down and put it back. Both the theme and the layout change
        // things the tree is built around - every brush in the first case, whether there
        // is an edge grip at all in the second - so both come through here.
        void Rebuild()
        {
            SaveCurrent(false);
            Note keep = current;
            current = null;
            BuildUi();
            BuildDock();
            SelectNote(keep != null ? keep : (notes.Count > 0 ? notes[0] : null), false);
            if (settingsOpen && settingsSheet != null) settingsSheet.Visibility = Visibility.Visible;
            if (shortcutsOpen && shortcutsSheet != null) shortcutsSheet.Visibility = Visibility.Visible;
            Place();
        }

        // Separate from SetTheme because following Windows means rethemeing with the
        // setting itself unchanged.
        void Retheme()
        {
            ApplyTheme();
            acrylicOk = Native.ApplyGlass(hwnd, DarkChrome);
            glassOn = GlassNow();
            Rebuild();
            BuildTrayMenu();
        }

        void SetLayout(string layout)
        {
            if (cfg.Layout == layout) return;
            if (cfg.Layout != "full") prevLayout = cfg.Layout;   // what F11 returns to
            cfg.Layout = layout;
            cfg.Save();
            Rebuild();
            if (expanded) { StopAnim(); PlayIn(); }
        }

        static WF.ToolStripMenuItem Item(string text, Action a)
        {
            var mi = new WF.ToolStripMenuItem(text);
            if (a != null) mi.Click += delegate { a(); };
            return mi;
        }

        // The sheet is systemGray5 in dark and white in light, the hovered row is
        // systemBlue, and the hairlines are opaqueSeparator.
        class AppleColors : WF.ProfessionalColorTable
        {
            readonly bool dark;
            public AppleColors(bool isDark) { dark = isDark; }

            D.Color Bg   { get { return dark ? D.Color.FromArgb(44, 44, 46) : D.Color.White; } }
            D.Color Hi   { get { return dark ? D.Color.FromArgb(10, 132, 255) : D.Color.FromArgb(0, 122, 255); } }
            D.Color Line { get { return dark ? D.Color.FromArgb(56, 56, 58) : D.Color.FromArgb(198, 198, 200); } }

            public override D.Color MenuItemSelected { get { return Hi; } }
            public override D.Color MenuItemSelectedGradientBegin { get { return Hi; } }
            public override D.Color MenuItemSelectedGradientEnd { get { return Hi; } }
            public override D.Color MenuItemBorder { get { return Hi; } }
            public override D.Color MenuBorder { get { return Line; } }
            public override D.Color ToolStripDropDownBackground { get { return Bg; } }
            public override D.Color ImageMarginGradientBegin { get { return Bg; } }
            public override D.Color ImageMarginGradientMiddle { get { return Bg; } }
            public override D.Color ImageMarginGradientEnd { get { return Bg; } }
            public override D.Color SeparatorDark { get { return Line; } }
            public override D.Color SeparatorLight { get { return Bg; } }
            public override D.Color CheckBackground { get { return Hi; } }
            public override D.Color CheckSelectedBackground { get { return Hi; } }
        }

        void SetSide(string side)
        {
            if (cfg.Side == side) return;
            SaveCurrent(false);
            cfg.Side = side;
            cfg.Save();
            Note keep = current;
            current = null;
            BuildUi();
            BuildDock();
            SelectNote(keep != null ? keep : (notes.Count > 0 ? notes[0] : null), false);
            if (settingsOpen && settingsSheet != null) settingsSheet.Visibility = Visibility.Visible;
            if (shortcutsOpen && shortcutsSheet != null) shortcutsSheet.Visibility = Visibility.Visible;
            Reposition();
        }

        static string ExePath() { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

        static bool IsStartupOn()
        {
            try
            {
                var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false);
                if (k == null) return false;
                object v = k.GetValue("NoteDock");
                k.Close();
                return v != null;
            }
            catch { return false; }
        }

        static void SetStartup(bool on)
        {
            try
            {
                var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (k == null) return;
                if (on) k.SetValue("NoteDock", "\"" + ExePath() + "\"");
                else k.DeleteValue("NoteDock", false);
                k.Close();
            }
            catch { }
        }

        void ExitApp()
        {
            DoubleTap.Stop();
            saveTimer.Stop();
            CommitTitle();
            SaveCurrent(false);
            try
            {
                Native.UnregisterHotKey(hwnd, 1);
                Native.UnregisterHotKey(hwnd, 2);
                Native.UnregisterHotKey(hwnd, 3);
            }
            catch { }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            Application.Current.Shutdown();
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x0312)   // WM_HOTKEY
            {
                int id = wp.ToInt32();
                if (id == 2) { Expand(true); NewNote(); }
                else if (id == 3) ToggleTab();
                else Toggle(true);
                handled = true;
            }

            // Windows announces a light/dark switch as a settings broadcast. Follow it
            // live, with nothing to restart: the appearance may have to change (theme is
            // system), and either way the acrylic tint just flipped, which is what
            // decides whether the glass is usable at all. Rebuilding the whole tree from
            // inside the hook would re-enter the message loop, so hand it to the
            // dispatcher instead.
            if (msg == 0x001A && cfg != null)   // WM_SETTINGCHANGE
            {
                string what = null;
                try { if (lp != IntPtr.Zero) what = Marshal.PtrToStringUni(lp); }
                catch { }
                if (what == "ImmersiveColorSet" &&
                    (WantDark() != DarkChrome || GlassNow() != glassOn))
                    Dispatcher.BeginInvoke((Action)delegate { Retheme(); });
            }
            return IntPtr.Zero;
        }

        // -------------------------------------------------------------- helpers

        static D.Icon MakeIcon()
        {
            var bmp = new D.Bitmap(32, 32);
            using (var g = D.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(D.Color.Transparent);
                // systemGray page with white rules: legible on both light and dark taskbars.
                using (var path = RoundRect(new D.RectangleF(6.5f, 4.5f, 19f, 23f), 5f))
                using (var b = new D.SolidBrush(D.Color.FromArgb(255, 142, 142, 147)))
                    g.FillPath(b, path);
                using (var p = new D.Pen(D.Color.FromArgb(255, 255, 255, 255), 2.2f))
                {
                    g.DrawLine(p, 10.5f, 11.5f, 21.5f, 11.5f);
                    g.DrawLine(p, 10.5f, 16.5f, 21.5f, 16.5f);
                    g.DrawLine(p, 10.5f, 21.5f, 17.5f, 21.5f);
                }
            }
            return D.Icon.FromHandle(bmp.GetHicon());
        }

        static D.Drawing2D.GraphicsPath RoundRect(D.RectangleF r, float rad)
        {
            var p = new D.Drawing2D.GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        const string ScrollBarXaml =
@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                     xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='{x:Type ScrollBar}'>
    <Setter Property='Width' Value='9'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ScrollBar}'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType='{x:Type Thumb}'>
                      <Border Width='5' CornerRadius='2.5' Background='THUMBCOLOR' HorizontalAlignment='Center'/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>
              </Track.IncreaseRepeatButton>
              <Track.DecreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>
              </Track.DecreaseRepeatButton>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }

    // ------------------------------------------------------------------ interop

    // Tap Ctrl twice to open or close. This cannot be a registered hotkey: Ctrl on its
    // own is not one, and taking Ctrl+Space or Alt+Space instead would seize a key
    // combination from every other application on the machine. A low-level keyboard hook
    // can watch for it without owning it - this one only reads, always calls the next
    // hook, and swallows nothing, so no other app can tell it is there.
    static class DoubleTap
    {
        const int WH_KEYBOARD_LL = 13, HC_ACTION = 0;
        const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
        const double GapMs = 350;           // fast enough to be deliberate, slow enough to hit

        delegate IntPtr Proc(int code, IntPtr wp, IntPtr lp);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int id, Proc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wp, IntPtr lp);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static IntPtr hook = IntPtr.Zero;
        static Proc keep;                   // the delegate has to outlive the hook, or it
                                            // is collected and the callback lands nowhere
        static Action fire;
        static bool held, tainted;
        static DateTime lastTap = DateTime.MinValue;

        public static void Start(Action onDoubleTap)
        {
            if (hook != IntPtr.Zero) return;
            fire = onDoubleTap;
            keep = Watch;
            try { hook = SetWindowsHookEx(WH_KEYBOARD_LL, keep, GetModuleHandle(null), 0); }
            catch { hook = IntPtr.Zero; }
            if (hook == IntPtr.Zero) keep = null;
        }

        public static void Stop()
        {
            if (hook == IntPtr.Zero) return;
            try { UnhookWindowsHookEx(hook); }
            catch { }
            hook = IntPtr.Zero;
            keep = null;
            held = false;
            tainted = false;
            lastTap = DateTime.MinValue;
        }

        static IntPtr Watch(int code, IntPtr wp, IntPtr lp)
        {
            // Every keystroke on the machine comes through here, and Windows quietly drops
            // a hook whose callback throws. Nothing gets out of this.
            try
            {
                if (code == HC_ACTION) Track(wp.ToInt32(), Marshal.ReadInt32(lp));
            }
            catch { }
            return CallNextHookEx(hook, code, wp, lp);
        }

        static bool IsCtrl(int vk)
        {
            return vk == VK_CONTROL || vk == VK_LCONTROL || vk == VK_RCONTROL;
        }

        // A tap only counts when Ctrl went down and came back up with nothing pressed in
        // between. That is the whole trick: without it, Ctrl+C then Ctrl+V reads as a
        // double tap - two Ctrl key-ups, comfortably inside 350ms - and the panel would
        // fly open every time somebody copied and pasted.
        static void Track(int msg, int vk)
        {
            bool down = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
            bool up = (msg == WM_KEYUP || msg == WM_SYSKEYUP);
            if (!down && !up) return;

            if (!IsCtrl(vk))
            {
                if (down) { tainted = true; lastTap = DateTime.MinValue; }
                return;
            }

            if (down)
            {
                if (!held) { held = true; tainted = false; }   // auto-repeat is not a new tap
                return;
            }

            held = false;
            if (tainted) { lastTap = DateTime.MinValue; return; }

            DateTime now = DateTime.UtcNow;
            if (lastTap != DateTime.MinValue && (now - lastTap).TotalMilliseconds <= GapMs)
            {
                lastTap = DateTime.MinValue;
                Action f = fire;
                if (f != null) f();
            }
            else lastTap = now;
        }
    }

    static class Native
    {
        public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004;

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        // Windows only lets the process that already holds the foreground hand it on. A
        // registered hotkey earns that right for us; a keyboard hook does not - so the
        // double-tap could open the panel but not put the caret in it, which makes it
        // useless for actually writing something down. Borrowing the foreground thread's
        // input queue for the length of one call is the long-standing way round it.
        public static void ForceForeground(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == h) return;
                uint pid;
                uint theirs = (fg == IntPtr.Zero) ? 0 : GetWindowThreadProcessId(fg, out pid);
                uint mine = GetCurrentThreadId();
                bool borrowed = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
                SetForegroundWindow(h);
                BringWindowToTop(h);
                if (borrowed) AttachThreadInput(mine, theirs, false);
            }
            catch { }
        }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        const int GWL_EXSTYLE = -20;
        const int WS_EX_TOOLWINDOW = 0x00000080;

        public static void HideFromAltTab(IntPtr h)
        {
            try
            {
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);
            }
            catch { }
        }

        const string Personalize =
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        static int Pref(string name, int fallback)
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(Personalize, name, fallback);
                return (v == null) ? fallback : Convert.ToInt32(v);
            }
            catch { return fallback; }
        }

        // The acrylic backdrop is not ours to colour. Its tint comes from the SYSTEM
        // light/dark setting rather than the app's, and with transparency effects switched
        // off it collapses to a flat fill in that same system colour. Either way a light
        // panel floated on a dark backdrop composites out grey - 87% white over #202020 is
        // #DEDEDE - and DwmSetWindowAttribute reports success regardless, so the only way
        // to know is to ask Windows what it intends to do. When it disagrees with us, use
        // the opaque brush instead: a solid Apple white beats a translucent grey.
        // What Windows itself is set to. "Apps" rather than "System": that is the one
        // governing application chrome, which is what NoteDock is.
        public static bool SystemDark() { return Pref("AppsUseLightTheme", 1) == 0; }

        public static bool GlassUsable(bool darkChrome)
        {
            if (Pref("EnableTransparency", 1) == 0) return false;
            return SystemDark() == darkChrome;
        }

        // Windows 11: dark titlebar + rounded corners + acrylic backdrop.
        // Returns true when the acrylic backdrop was accepted (Win11 22H2+).
        public static bool ApplyGlass(IntPtr h, bool darkChrome)
        {
            try
            {
                int dark = darkChrome ? 1 : 0;
                DwmSetWindowAttribute(h, 20, ref dark, 4);                  // USE_IMMERSIVE_DARK_MODE
                int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);  // WINDOW_CORNER_PREFERENCE = ROUND
                int acrylic = 3;                                            // SYSTEMBACKDROP_TYPE = TRANSIENTWINDOW
                return DwmSetWindowAttribute(h, 38, ref acrylic, 4) == 0;
            }
            catch { return false; }
        }
    }
}
