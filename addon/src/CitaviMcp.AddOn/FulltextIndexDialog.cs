using System;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;
using static CitaviMcp.AddOn.UiText;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Non-blocking WinForms dialog displaying live fulltext index progress, coverage summary,
    /// and cancellation controls without freezing Citavi's UI thread.
    /// </summary>
    internal sealed class FulltextIndexDialog : Form
    {
        private readonly string _projectName;
        private readonly PictureBox _iconBox;
        private readonly Label _titleLabel;
        private readonly Label _statusLabel;
        private readonly ProgressBar _progressBar;
        private readonly Button _cancelBuildBtn;
        private readonly Button _updateBtn;
        private readonly Button _closeBtn;
        private readonly System.Windows.Forms.Timer _pollTimer;

        private int _pollInFlight;
        private bool _starting;
        private string _actionError;

        private FulltextIndexDialog(IWin32Window owner, string projectName, string initialMessage, Func<JToken> startAction)
        {
            _projectName = projectName;
            _starting = startAction != null;

            Text = "Citavi MCP — " + T("Fulltext Index");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(620, 280);

            _iconBox = new PictureBox
            {
                Location = new Point(20, 20),
                Size = new Size(64, 64),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = MenuIcons.CitaviMcpLarge(64),
            };

            _titleLabel = new Label
            {
                Location = new Point(100, 20),
                AutoSize = true,
                MaximumSize = new Size(500, 0),
                Font = new Font(Font.FontFamily, Font.Size + 0.5f, FontStyle.Bold),
                Text = string.IsNullOrWhiteSpace(projectName) ? T("Fulltext Index") : T("Project: {0}", projectName),
            };

            _statusLabel = new Label
            {
                Location = new Point(100, 48),
                Size = new Size(500, 142),
                Text = initialMessage ?? T("Loading fulltext index status..."),
            };

            _progressBar = new ProgressBar
            {
                Location = new Point(20, 198),
                Size = new Size(580, 20),
                Minimum = 0,
                Maximum = 100,
                Style = _starting ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous,
            };

            _cancelBuildBtn = new Button
            {
                Text = T("Cancel Build"),
                AutoSize = true,
                MinimumSize = new Size(105, 28),
                Margin = new Padding(0, 0, 10, 0),
                Enabled = false,
            };
            _cancelBuildBtn.Click += (s, e) => TriggerCancel();

            _updateBtn = new Button
            {
                Text = T("Update Index"),
                AutoSize = true,
                MinimumSize = new Size(110, 28),
                Margin = Padding.Empty,
                Enabled = !_starting,
            };
            _updateBtn.Click += (s, e) => TriggerAction(
                T("Starting incremental index update..."),
                () => IndexProcessClient.PostJson("/index/build", new { project = _projectName, force = false, waitSeconds = 0 }));

            _closeBtn = new Button
            {
                Text = T("Close"),
                DialogResult = DialogResult.OK,
                Location = new Point(515, 232),
                Size = new Size(85, 28),
            };

            Controls.Add(_iconBox);
            Controls.Add(_titleLabel);
            Controls.Add(_statusLabel);
            Controls.Add(_progressBar);
            // Side by side whatever their width is: it depends on the language.
            var buildButtons = new FlowLayoutPanel { Location = new Point(20, 232), Size = new Size(485, 30), WrapContents = false };
            buildButtons.Controls.Add(_cancelBuildBtn);
            buildButtons.Controls.Add(_updateBtn);
            Controls.Add(buildButtons);
            Controls.Add(_closeBtn);

            AcceptButton = _closeBtn;
            CancelButton = _closeBtn;

            _pollTimer = new System.Windows.Forms.Timer { Interval = 800 };
            _pollTimer.Tick += (s, e) => PollStatusAsync();

            Shown += (s, e) =>
            {
                _pollTimer.Start();
                if (startAction != null)
                {
                    TriggerAction(initialMessage, startAction);
                }
                else
                {
                    PollStatusAsync();
                }
            };

            FormClosing += (s, e) => _pollTimer.Stop();
            FormClosed += (s, e) => _iconBox.Image = null;
        }

        public static void ShowStatus(IWin32Window owner, string projectName)
        {
            using (var dlg = new FulltextIndexDialog(owner, projectName, T("Loading fulltext index status..."), null))
            {
                ShowModal(dlg, owner);
            }
        }

        public static void ShowAndStart(IWin32Window owner, string projectName, string initialMessage, Func<JToken> startAction)
        {
            using (var dlg = new FulltextIndexDialog(owner, projectName, initialMessage, startAction))
            {
                ShowModal(dlg, owner);
            }
        }

        private static void ShowModal(FulltextIndexDialog dlg, IWin32Window owner)
        {
            try
            {
                if (owner != null) dlg.ShowDialog(owner);
                else dlg.ShowDialog();
            }
            finally
            {
                dlg._iconBox.Image = null;
            }
        }

        private void TriggerAction(string message, Func<JToken> action)
        {
            _actionError = null;
            _starting = true;
            _statusLabel.Text = message;
            _progressBar.Style = ProgressBarStyle.Marquee;
            _updateBtn.Enabled = false;
            _cancelBuildBtn.Enabled = false;

            Task.Run(() =>
            {
                try
                {
                    var result = action() as JObject;
                    SafeUi(() =>
                    {
                        _starting = false;
                        if (result != null) ApplyStatusPayload(result);
                    });
                }
                catch (Exception ex)
                {
                    SafeUi(() =>
                    {
                        _starting = false;
                        _actionError = ex.GetBaseException().Message;
                        _progressBar.Style = ProgressBarStyle.Continuous;
                        _progressBar.Value = 0;
                        _statusLabel.Text = T("Error: {0}", _actionError);
                        _updateBtn.Enabled = true;
                        _cancelBuildBtn.Enabled = false;
                    });
                }
            });
        }

        private void TriggerCancel()
        {
            _cancelBuildBtn.Enabled = false;
            _statusLabel.Text = T("Cancelling build (saving completed progress)...");
            Task.Run(() =>
            {
                try
                {
                    IndexProcessClient.PostJson("/index/cancel", new { project = _projectName });
                }
                catch
                {
                    // Ignore transient errors while cancelling; next poll reflects final state.
                }
            });
        }

        private void PollStatusAsync()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (Interlocked.CompareExchange(ref _pollInFlight, 1, 0) != 0) return;

            Task.Run(() =>
            {
                try
                {
                    var status = IndexProcessClient.PostJson("/index/status", new
                    {
                        project = _projectName,
                        includeReferences = false,
                    }) as JObject;

                    SafeUi(() =>
                    {
                        if (!_starting && string.IsNullOrEmpty(_actionError) && status != null)
                            ApplyStatusPayload(status);
                    });
                }
                catch (Exception ex)
                {
                    SafeUi(() =>
                    {
                        if (!_starting)
                            _statusLabel.Text = T("Status unavailable: {0}", ex.GetBaseException().Message);
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _pollInFlight, 0);
                }
            });
        }

        private void ApplyStatusPayload(JObject payload)
        {
            var build = payload["build"] as JObject;
            var state = (string)build?["state"] ?? "idle";
            var isRunning = string.Equals(state, "running", StringComparison.OrdinalIgnoreCase);

            var sb = new StringBuilder();
            if (isRunning)
            {
                var total = (int?)build["totalReferences"] ?? 0;
                var processed = (int?)build["processedReferences"] ?? 0;
                var indexed = (int?)build["indexedReferences"] ?? 0;
                var reused = (int?)build["reusedReferences"] ?? 0;
                var chunks = (int?)build["totalChunks"] ?? 0;
                var current = (string)build["currentReference"];

                sb.AppendLine(T("Status: Running ({0} / {1} references)", processed, total));
                sb.AppendLine(T("Indexed: {0}   Reused: {1}   Passages: {2}", indexed, reused, chunks));
                if (!string.IsNullOrWhiteSpace(current))
                    sb.AppendLine(T("Current: {0}", Truncate(current, 70)));
                sb.AppendLine(T("You may close this window. Indexing continues in the background."));

                if (total > 0)
                {
                    _progressBar.Style = ProgressBarStyle.Continuous;
                    _progressBar.Value = Math.Max(0, Math.Min(100, (int)Math.Round(processed * 100.0 / total)));
                }
                else
                {
                    _progressBar.Style = ProgressBarStyle.Marquee;
                }

                _cancelBuildBtn.Enabled = true;
                _updateBtn.Enabled = false;
            }
            else
            {
                var exists = (bool?)payload["exists"] ?? false;
                if (exists)
                {
                    var totalRefs = (int?)payload["totalReferences"] ?? 0;
                    var indexedRefs = (int?)payload["indexedReferences"] ?? 0;
                    var sidecars = (int?)payload["sidecarReferences"] ?? 0;
                    var missingText = (int?)payload["missingTextReferences"] ?? 0;
                    var missingLocal = (int?)payload["missingLocalReferences"] ?? 0;
                    var errors = (int?)payload["errorReferences"] ?? 0;
                    var chunks = (int?)payload["totalChunks"] ?? 0;
                    var lastBuilt = (string)payload["lastBuiltUtc"];

                    var headerState = string.Equals(state, "cancelled", StringComparison.OrdinalIgnoreCase)
                        ? T("Cancelled (partial checkpoint saved)")
                        : (string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase) ? T("Failed") : T("Ready"));

                    sb.AppendLine(T("Status: {0}", headerState));
                    sb.AppendLine(T("Indexed references: {0} / {1}   Passages: {2}   Sidecars: {3}", indexedRefs, totalRefs, chunks, sidecars));
                    sb.AppendLine(T("Missing text: {0}   Missing local PDF: {1}   Errors: {2}", missingText, missingLocal, errors));
                    if (payload["semantic"] is JObject semantic)
                    {
                        sb.AppendLine(T("Semantic search: {0} / {1} passages ({2})",
                            (int?)semantic["embeddedChunks"] ?? 0, (int?)semantic["totalChunks"] ?? 0, SemanticState((string)semantic["state"])));
                        var semanticErr = (string)semantic["error"];
                        if (!string.IsNullOrWhiteSpace(semanticErr))
                            sb.AppendLine(T("Semantic search error: {0}", Truncate(semanticErr, 90)));
                    }
                    if (!string.IsNullOrWhiteSpace(lastBuilt))
                        sb.AppendLine(T("Last built (UTC): {0}", lastBuilt));
                    var buildErr = (string)build?["error"];
                    if (!string.IsNullOrWhiteSpace(buildErr))
                        sb.AppendLine(T("Last error: {0}", Truncate(buildErr, 90)));

                    _progressBar.Style = ProgressBarStyle.Continuous;
                    _progressBar.Value = 100;
                }
                else
                {
                    if (string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase))
                        sb.AppendLine(T("Last build failed: {0}", Truncate((string)build?["error"] ?? T("unknown error"), 110)));
                    else if (string.Equals(state, "cancelled", StringComparison.OrdinalIgnoreCase))
                        sb.AppendLine(T("Build cancelled before first checkpoint."));
                    else
                        sb.AppendLine(T("No local fulltext index exists yet for this project."));

                    sb.AppendLine(T("Use Update Index or select references to build the search index."));
                    _progressBar.Style = ProgressBarStyle.Continuous;
                    _progressBar.Value = 0;
                }

                _cancelBuildBtn.Enabled = false;
                _updateBtn.Enabled = true;
            }

            _statusLabel.Text = sb.ToString().TrimEnd();
        }

        private static string SemanticState(string state)
        {
            switch (state)
            {
                case "idle": return T("idle");
                case "preparing": return T("preparing");
                case "running": return T("running");
                case "failed": return T("failed");
                default: return state;
            }
        }

        private void SafeUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch
            {
                // Ignore if form closed mid-dispatch.
            }
        }

        private static string Truncate(string s, int max) =>
            string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max - 3) + "...";

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pollTimer?.Dispose();
                if (_iconBox != null) _iconBox.Image = null;
            }
            base.Dispose(disposing);
        }
    }
}
