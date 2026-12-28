using System;
using System.Drawing;
using System.Windows.Forms;

namespace MusicBeePlugin
{
    // Opened from the panel header's right-click "Settings..." menu
    // (Plugin.GetMenuItems). There's no documented way to reuse or share state
    // with the native Track Information panel's own config dialog, so this is a
    // dedicated one, modeled after what the native dialog offers: up to 12
    // free text rows using <Tag> placeholders (each with an optional font and
    // colour), an artwork position, and a rating toggle.
    internal class ConfigForm : Form
    {
        private const int RowTop = 16;
        private const int RowHeight = 26;

        private readonly TextBox[] rowBoxes = new TextBox[PanelSettings.RowCount];
        private readonly Button[] fontButtons = new Button[PanelSettings.RowCount];
        private readonly Button[] colorButtons = new Button[PanelSettings.RowCount];
        private readonly Button[] resetButtons = new Button[PanelSettings.RowCount];
        // edited copies, only stored on OK
        private readonly Font[] rowFonts = (Font[])PanelSettings.RowFonts.Clone();
        private readonly Color?[] rowColors = (Color?[])PanelSettings.RowColors.Clone();
        private readonly Font defaultFont;
        private readonly ToolTip toolTip = new ToolTip();
        private static int[] _customColors;
        private readonly ComboBox artworkPositionCombo;
        private readonly CheckBox ratingCheck;
        private readonly CheckBox propertiesCheck;

        public ConfigForm(Font defaultFont)
        {
            this.defaultFont = defaultFont;

            Text = "Information Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, RowTop + PanelSettings.RowCount * RowHeight + 166);

            for (int i = 0; i < PanelSettings.RowCount; i++)
            {
                int y = RowTop + i * RowHeight;

                var label = new Label
                {
                    Text = $"Row {i + 1}:",
                    AutoSize = true,
                    Location = new Point(16, y + 3),
                };

                var box = new TextBox
                {
                    Location = new Point(80, y),
                    Width = 300,
                    Text = PanelSettings.Rows[i],
                };

                rowBoxes[i] = box;
                Controls.Add(label);
                Controls.Add(box);
                AddStyleButtons(i, y);
            }

            int hintY = RowTop + PanelSettings.RowCount * RowHeight + 4;
            var hintLabel = new Label
            {
                Text = "Tags use MusicBee's own field names, e.g. <Title> <Artist> <Album> <Album Artist> <Genre> <Full Year>",
                AutoSize = true,
                MaximumSize = new Size(588, 0),
                Location = new Point(16, hintY),
                ForeColor = SystemColors.GrayText,
            };
            Controls.Add(hintLabel);

            int artworkY = hintY + 36;
            var artworkLabel = new Label
            {
                Text = "Artwork position:",
                AutoSize = true,
                Location = new Point(16, artworkY + 3),
            };
            artworkPositionCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(120, artworkY),
                Width = 120,
            };
            artworkPositionCombo.Items.AddRange(Enum.GetNames(typeof(ArtworkPosition)));
            artworkPositionCombo.SelectedItem = PanelSettings.ArtworkPosition.ToString();
            Controls.Add(artworkLabel);
            Controls.Add(artworkPositionCombo);

            int ratingY = artworkY + 30;
            ratingCheck = new CheckBox
            {
                Text = "Show track rating (editable)",
                AutoSize = true,
                Location = new Point(16, ratingY),
                Checked = PanelSettings.ShowRating,
            };
            Controls.Add(ratingCheck);

            int propertiesY = ratingY + 26;
            propertiesCheck = new CheckBox
            {
                Text = "Show track properties (type, sample rate, bitrate, channels, duration)",
                AutoSize = true,
                Location = new Point(16, propertiesY),
                Checked = PanelSettings.ShowTrackProperties,
            };
            Controls.Add(propertiesCheck);

            int buttonY = propertiesY + 34;
            var okButton = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(440, buttonY) };
            var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(528, buttonY) };
            Controls.Add(okButton);
            Controls.Add(cancelButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        private void AddStyleButtons(int row, int y)
        {
            fontButtons[row] = new Button { Location = new Point(388, y - 1), Size = new Size(154, 22), AutoEllipsis = true };
            fontButtons[row].Click += (s, e) => PickFont(row);

            colorButtons[row] = new Button { Location = new Point(546, y - 1), Size = new Size(26, 22), FlatStyle = FlatStyle.Flat };
            colorButtons[row].Click += (s, e) => PickColor(row);
            toolTip.SetToolTip(colorButtons[row], "Text colour");

            resetButtons[row] = new Button { Text = "X", Location = new Point(576, y - 1), Size = new Size(26, 22) };
            resetButtons[row].Click += (s, e) =>
            {
                rowFonts[row] = null;
                rowColors[row] = null;
                UpdateStyleButtons(row);
            };
            toolTip.SetToolTip(resetButtons[row], "Use the default font and colour");

            Controls.Add(fontButtons[row]);
            Controls.Add(colorButtons[row]);
            Controls.Add(resetButtons[row]);
            UpdateStyleButtons(row);
        }

        private void UpdateStyleButtons(int row)
        {
            Font font = rowFonts[row];
            string text = "Default font";
            if (font != null)
            {
                text = $"{font.FontFamily.Name}, {font.SizeInPoints:0.##}pt";
                if (font.Style != FontStyle.Regular)
                    text += $", {font.Style}";
            }
            fontButtons[row].Text = text;
            toolTip.SetToolTip(fontButtons[row], text);

            // no colour chosen: a "-" on a plain button
            colorButtons[row].BackColor = rowColors[row] ?? SystemColors.Control;
            colorButtons[row].Text = rowColors[row] == null ? "-" : "";
            resetButtons[row].Enabled = font != null || rowColors[row] != null;
        }

        // The standard font dialog, with the same options MusicBee's own font
        // settings use.
        private void PickFont(int row)
        {
            Font initial = rowFonts[row] ?? defaultFont;
            // show the title's default look as the starting point
            if (rowFonts[row] == null && rowBoxes[row].Text.IndexOf("<Title>", StringComparison.OrdinalIgnoreCase) >= 0
                && initial.FontFamily.IsStyleAvailable(FontStyle.Bold))
            {
                initial = new Font(initial, FontStyle.Bold);
            }

            using (var dialog = new FontDialog { FontMustExist = true, AllowVerticalFonts = false, Font = initial })
            {
                try
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    rowFonts[row] = dialog.Font;
                }
                catch (ArgumentException)
                {
                    // thrown by the dialog for fonts GDI+ can't use
                    MessageBox.Show(this, "This font can't be used, please choose a TrueType font.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            UpdateStyleButtons(row);
        }

        private void PickColor(int row)
        {
            using (var dialog = new ColorDialog { FullOpen = true, CustomColors = _customColors, Color = rowColors[row] ?? Color.Black })
            {
                DialogResult result = dialog.ShowDialog(this);
                _customColors = dialog.CustomColors;
                if (result != DialogResult.OK) return;
                rowColors[row] = Color.FromArgb(255, dialog.Color);
            }
            UpdateStyleButtons(row);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                toolTip.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (DialogResult == DialogResult.OK)
            {
                for (int i = 0; i < PanelSettings.RowCount; i++)
                {
                    PanelSettings.Rows[i] = rowBoxes[i].Text;
                    PanelSettings.RowFonts[i] = rowFonts[i];
                    PanelSettings.RowColors[i] = rowColors[i];
                }

                if (Enum.TryParse(artworkPositionCombo.SelectedItem as string, out ArtworkPosition position))
                    PanelSettings.ArtworkPosition = position;

                PanelSettings.ShowRating = ratingCheck.Checked;
                PanelSettings.ShowTrackProperties = propertiesCheck.Checked;

                PanelSettings.Save();
            }
        }
    }
}
