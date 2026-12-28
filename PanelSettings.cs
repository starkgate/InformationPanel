using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using static MusicBeePlugin.Plugin;

namespace MusicBeePlugin
{
    internal enum ArtworkPosition
    {
        None,
        Above,
        Below,
        Left,
        Right,
    }

    internal enum TrackSource
    {
        PlayingTrack,
        SelectedTrack,
    }

    // Panel configuration, editable via the panel header's right-click "Settings..."
    // menu (Plugin.GetMenuItems). Persisted as a plain key=value text file.
    internal static class PanelSettings
    {
        public const int RowCount = 12;

        public static ArtworkPosition ArtworkPosition = ArtworkPosition.Below;
        public static bool ShowRating = true;
        public static bool ShowTrackProperties = false;
        public static TrackSource TrackSource = TrackSource.PlayingTrack;

        // Each row is free text using MusicBee-style <Tag> placeholders, e.g.
        // "<Title>" or "by <Artist>". Empty rows are hidden. Multi-value tags
        // (Artist, Genre) are split into individually clickable segments.
        public static string[] Rows = new[]
        {
            "<Title>",
            "by <Artist>",
            "on <Album>",
            "<Genre>",
            "",
            "",
            "",
            "",
            "",
            "",
            "",
            "",
        };

        // Per-row overrides; null means MusicBee's default font / the skin's colour.
        public static readonly Font[] RowFonts = new Font[RowCount];
        public static readonly Color?[] RowColors = new Color?[RowCount];

        private static string SettingsPath =>
            Path.Combine(mbApi.Setting_GetPersistentStoragePath(), "Information", "settings.txt");

        public static void Load()
        {
            try
            {
                string path = SettingsPath;
                if (!File.Exists(path)) return;

                var values = new Dictionary<string, string>();
                foreach (var line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    values[line.Substring(0, eq)] = line.Substring(eq + 1);
                }

                if (values.TryGetValue(nameof(ArtworkPosition), out string ap) && Enum.TryParse(ap, out ArtworkPosition parsedAp))
                    ArtworkPosition = parsedAp;

                if (values.TryGetValue(nameof(ShowRating), out string sr) && bool.TryParse(sr, out bool parsedSr))
                    ShowRating = parsedSr;

                if (values.TryGetValue(nameof(ShowTrackProperties), out string stp) && bool.TryParse(stp, out bool parsedStp))
                    ShowTrackProperties = parsedStp;

                if (values.TryGetValue(nameof(TrackSource), out string ts) && Enum.TryParse(ts, out TrackSource parsedTs))
                    TrackSource = parsedTs;

                for (int i = 0; i < RowCount; i++)
                {
                    if (values.TryGetValue($"Row{i + 1}", out string rowValue))
                        Rows[i] = rowValue;
                    if (values.TryGetValue($"Row{i + 1}Font", out string rowFont))
                        RowFonts[i] = ParseFont(rowFont);
                    if (values.TryGetValue($"Row{i + 1}Color", out string rowColor))
                        RowColors[i] = ParseColor(rowColor);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Error loading Information settings", ex);
            }
        }

        public static void Save()
        {
            try
            {
                string path = SettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                var lines = new List<string>
                {
                    $"{nameof(ArtworkPosition)}={ArtworkPosition}",
                    $"{nameof(ShowRating)}={ShowRating}",
                    $"{nameof(ShowTrackProperties)}={ShowTrackProperties}",
                    $"{nameof(TrackSource)}={TrackSource}",
                };
                for (int i = 0; i < RowCount; i++)
                {
                    lines.Add($"Row{i + 1}={Rows[i]}");
                    if (RowFonts[i] != null)
                        lines.Add($"Row{i + 1}Font={FormatFont(RowFonts[i])}");
                    if (RowColors[i] is Color color)
                        lines.Add($"Row{i + 1}Color={FormatColor(color)}");
                }

                File.WriteAllLines(path, lines);
            }
            catch (Exception ex)
            {
                Logger.Error("Error saving Information settings", ex);
            }
        }

        // "<size in points>|<style>|<family>", e.g. "12|Bold, Italic|Segoe UI"
        private static string FormatFont(Font font) =>
            $"{font.SizeInPoints.ToString("0.##", CultureInfo.InvariantCulture)}|{font.Style}|{font.FontFamily.Name}";

        private static Font ParseFont(string value)
        {
            string[] parts = value.Split(new[] { '|' }, 3);
            if (parts.Length != 3
                || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float size)
                || !Enum.TryParse(parts[1], out FontStyle style))
            {
                return null;
            }

            try
            {
                return new Font(parts[2], size, style, GraphicsUnit.Point);
            }
            catch (ArgumentException ex)
            {
                Logger.Error($"Can't use the saved font '{value}'", ex);
                return null;
            }
        }

        private static string FormatColor(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private static Color? ParseColor(string value)
        {
            if (value.Length == 7 && value[0] == '#'
                && int.TryParse(value.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            {
                return Color.FromArgb(255, Color.FromArgb(rgb));
            }
            return null;
        }
    }
}
