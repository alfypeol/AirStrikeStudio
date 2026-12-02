using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Interactive update dialog for downloading, verifying, and installing a newer GitHub Release.
    /// </summary>
    public sealed class UpdateDialog : Form
    {
        private readonly ReleaseInfo release;
        private readonly Func<bool> hasUnsavedChanges;
        private readonly ProgressBar progressBar;
        private readonly Label statusLabel;
        private readonly Button btnInstall;
        private readonly Button btnGitHub;
        private readonly Button btnClose;
        private CancellationTokenSource downloadCts;
        private bool busy;

        public bool UpdateInstalledAndRestarting { get; private set; }

        public UpdateDialog(ReleaseInfo releaseInfo, Version currentVersion, Func<bool> unsavedCheck = null)
        {
            release = releaseInfo ?? throw new ArgumentNullException(nameof(releaseInfo));
            hasUnsavedChanges = unsavedCheck;

            Text = "Software Update — AirStrike Map Studio";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(540, 390);
            Font = EditorTheme.UiRegular;

            string curText = currentVersion != null
                ? $"v{currentVersion.Major}.{currentVersion.Minor}.{Math.Max(0, currentVersion.Build)}"
                : "v" + AppUpdater.CurrentVersionString;
            string newText = string.IsNullOrWhiteSpace(release.TagName)
                ? $"v{release.Version}"
                : release.TagName;

            var lblHeader = new Label
            {
                Text = $"A new version of AirStrike Map Studio is available ({newText})",
                Font = EditorTheme.UiSubheadBold,
                Location = new Point(16, 14),
                Size = new Size(508, 24),
            };

            string sizeText = release.AssetSizeBytes > 0
                ? $" • Package: {release.AssetName} ({release.AssetSizeBytes / (1024.0 * 1024.0):0.0} MB)"
                : "";
            var lblSub = new Label
            {
                Text = $"Installed: {curText}  →  Latest: {newText}{sizeText}",
                Font = EditorTheme.UiCaption,
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(16, 40),
                Size = new Size(508, 20),
            };

            var lblNotes = new Label
            {
                Text = "What's new:",
                Font = EditorTheme.UiBold,
                Location = new Point(16, 68),
                AutoSize = true,
            };

            string notes = string.IsNullOrWhiteSpace(release.ReleaseNotes)
                ? "(No release notes provided for this release.)"
                : release.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

            var txtNotes = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Font = EditorTheme.MonoSmall,
                Text = notes,
                Location = new Point(16, 90),
                Size = new Size(508, 198),
                TabStop = false,
            };

            progressBar = new ProgressBar
            {
                Location = new Point(16, 298),
                Size = new Size(508, 18),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Visible = false,
            };

            statusLabel = new Label
            {
                Text = string.IsNullOrWhiteSpace(release.DownloadUrl)
                    ? "No .zip package was attached to this release. You can download it from GitHub."
                    : "Your editor preferences and recovery backups will be preserved automatically.",
                Font = EditorTheme.UiCaption,
                Location = new Point(16, 320),
                Size = new Size(508, 20),
            };

            btnInstall = new Button
            {
                Text = "Download && Install Update",
                Font = EditorTheme.UiBold,
                Location = new Point(16, 348),
                Size = new Size(195, 30),
                BackColor = Color.FromArgb(22, 163, 74),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Enabled = !string.IsNullOrWhiteSpace(release.DownloadUrl),
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += OnInstallClick;

            btnGitHub = new Button
            {
                Text = "Open on GitHub",
                Location = new Point(220, 348),
                Size = new Size(124, 30),
            };
            btnGitHub.Click += (s, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(release.HtmlUrl) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open browser: " + ex.Message, "Open Release Page", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnClose = new Button
            {
                Text = "Later",
                Location = new Point(432, 348),
                Size = new Size(92, 30),
            };
            btnClose.Click += (s, e) =>
            {
                if (busy)
                {
                    downloadCts?.Cancel();
                    btnClose.Enabled = false;
                    statusLabel.Text = "Cancelling download…";
                }
                else
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };

            Controls.AddRange(new Control[]
            {
                lblHeader, lblSub, lblNotes, txtNotes, progressBar, statusLabel, btnInstall, btnGitHub, btnClose
            });

            CancelButton = btnClose;
            EditorTheme.ApplyToDialog(this);
        }

        private async void OnInstallClick(object sender, EventArgs e)
        {
            if (busy) return;

            if (hasUnsavedChanges != null && hasUnsavedChanges())
            {
                var warn = MessageBox.Show(
                    this,
                    "You have unsaved map changes. Installing the update will close and restart AirStrike Map Studio.\n\n" +
                    "Click Cancel to save your map first, or OK to continue updating now.",
                    "Unsaved Changes",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (warn != DialogResult.OK) return;
            }

            busy = true;
            btnInstall.Enabled = false;
            btnGitHub.Enabled = false;
            btnClose.Text = "Cancel";
            progressBar.Visible = true;
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            statusLabel.Text = "Starting download…";

            downloadCts = new CancellationTokenSource();
            var progress = new Progress<(long BytesRead, long TotalBytes)>(p =>
            {
                if (IsDisposed) return;
                if (p.TotalBytes > 0)
                {
                    int pct = (int)Math.Max(0, Math.Min(100, (p.BytesRead * 100L) / p.TotalBytes));
                    progressBar.Style = ProgressBarStyle.Continuous;
                    progressBar.Value = pct;
                    statusLabel.Text = $"Downloading {release.AssetName}: {p.BytesRead / (1024.0 * 1024.0):0.0} / {p.TotalBytes / (1024.0 * 1024.0):0.0} MB ({pct}%)";
                }
                else
                {
                    progressBar.Style = ProgressBarStyle.Marquee;
                    statusLabel.Text = $"Downloading {release.AssetName}: {p.BytesRead / (1024.0 * 1024.0):0.0} MB…";
                }
            });

            try
            {
                var staged = await AppUpdater.DownloadAndExtractAsync(release, progress, downloadCts.Token);
                if (IsDisposed) return;

                progressBar.Style = ProgressBarStyle.Continuous;
                progressBar.Value = 100;
                statusLabel.Text = "Verified! Applying update and restarting AirStrike Map Studio…";
                Refresh();

                AppUpdater.LaunchUpdaterAndPrepareExit(staged.StagingRoot, staged.PayloadDir);
                UpdateInstalledAndRestarting = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    statusLabel.Text = "Update download cancelled.";
                    ResetButtonsAfterFailure();
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    statusLabel.Text = "Update failed: " + ex.Message;
                    MessageBox.Show(
                        this,
                        "Could not install update automatically:\n\n" + ex.Message +
                        "\n\nYou can still download it manually using 'Open on GitHub'.",
                        "Update Failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    ResetButtonsAfterFailure();
                }
            }
            finally
            {
                downloadCts?.Dispose();
                downloadCts = null;
            }
        }

        private void ResetButtonsAfterFailure()
        {
            busy = false;
            progressBar.Visible = false;
            btnInstall.Enabled = !string.IsNullOrWhiteSpace(release.DownloadUrl);
            btnGitHub.Enabled = true;
            btnClose.Enabled = true;
            btnClose.Text = "Later";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && !UpdateInstalledAndRestarting)
            {
                downloadCts?.Cancel();
            }
            base.OnFormClosing(e);
        }
    }
}
