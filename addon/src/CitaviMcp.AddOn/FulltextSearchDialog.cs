using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CitaviMcp.AddOn.Fulltext;
using Newtonsoft.Json.Linq;
using static CitaviMcp.AddOn.UiText;

namespace CitaviMcp.AddOn
{
    internal sealed class FulltextSearchDialog : Form
    {
        private sealed class SearchHitItem
        {
            public string ChunkId;
            public string ReferenceId;
            public string LocationId;
            public string ShortCitation;
            public int PdfPage;
            public string PrintedPage;
            public string Section;
            public string Language;
            public string TextSource;
            public string SourceType;
            public double Score;
            public string MatchedBy;
            public string Text;
            public bool SecondaryClaim;
        }

        private sealed class PdfYellowHighlightState
        {
            public object PdfViewControl;
            public object Viewer;
            public object ToolsLayer;
            public int Page;
            public List<double[]> Rects;
            public bool Hooked;
        }

        private const string SearchHighlightTag = "CitaviMcp.SearchHighlight";

        private static readonly ConditionalWeakTable<object, PdfYellowHighlightState> ActivePdfHighlights =
            new ConditionalWeakTable<object, PdfYellowHighlightState>();

        private static readonly Dictionary<Form, FulltextSearchDialog> OpenDialogs =
            new Dictionary<Form, FulltextSearchDialog>();

        private readonly bool _embedded;
        private readonly Form _mainForm;
        private readonly string _projectName;

        private readonly TextBox _txtQuery;
        private readonly Button _btnSearch;
        private readonly Button _btnIndexStatus;

        private readonly ComboBox _cmbSourceType;
        private readonly ComboBox _cmbLanguage;
        private readonly ComboBox _cmbMode;
        private readonly CheckBox _chkIncludeRefs;
        private readonly NumericUpDown _numPerRef;
        private readonly NumericUpDown _numLimit;

        private readonly ListView _lstHits;
        private readonly Label _lblPassageHeader;
        private readonly RichTextBox _txtPassage;

        private readonly Button _btnGoToRef;
        private readonly Button _btnCopyPassage;
        private readonly Button _btnCreateKi;
        private readonly Button _btnClose;
        private readonly Label _lblCoverage;

        private long _searchGeneration;
        private long _passageGeneration;
        private List<SearchHitItem> _currentHits = new List<SearchHitItem>();
        private string[] _currentQueryTerms = Array.Empty<string>();

        private SearchHitItem _selectedHit;
        private string _selectedFullText;
        private string _selectedShortCitation;
        private System.Windows.Forms.Timer _pdfNavTimer;

        private FulltextSearchDialog(Form mainForm, string projectName, bool embedded = false)
        {
            _embedded = embedded;
            _mainForm = mainForm;
            _projectName = projectName ?? "";

            Text = string.IsNullOrEmpty(_projectName)
                ? "Citavi MCP - Fulltext Search"
                : "Citavi MCP - Fulltext Search (" + _projectName + ")";
            Size = new Size(920, 680);
            MinimumSize = new Size(760, 520);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            try
            {
                var logo = MenuIcons.CitaviMcpLarge(64) as Bitmap;
                if (logo != null)
                {
                    Icon = Icon.FromHandle(logo.GetHicon());
                }
            }
            catch
            {
                // Non-critical if icon handle creation fails.
            }

            // 1. Top search row
            var topPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(10, 6, 10, 2),
                ColumnCount = 4,
                RowCount = 1,
            };
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var lblQuery = new Label
            {
                Text = T("Query:", "Aranan:"),
                AutoSize = true,
                Anchor = AnchorStyles.Left,
            };

            _txtQuery = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
            };

            _btnSearch = new Button
            {
                Text = T("Search", "Ara"),
                Width = 92,
                Height = 26,
                Anchor = AnchorStyles.Right,
                UseVisualStyleBackColor = true,
            };
            _btnSearch.Click += (s, e) => RunSearchAsync();

            _btnIndexStatus = new Button
            {
                Text = T("Index Status...", "Dizin durumu..."),
                Width = 116,
                Height = 26,
                Anchor = AnchorStyles.Right,
                UseVisualStyleBackColor = true,
            };
            _btnIndexStatus.Click += (s, e) =>
            {
                try
                {
                    FulltextIndexDialog.ShowStatus(this, _projectName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            // Filter row
            var filterFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 0, 10, 6),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
            };

            filterFlow.Controls.Add(new Label
            {
                Text = T("Source:", "Kaynak türü:"),
                AutoSize = true,
                Margin = new Padding(0, 5, 4, 0),
            });

            _cmbSourceType = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 128,
                Margin = new Padding(0, 1, 12, 0),
            };
            _cmbSourceType.Items.AddRange(new object[] { T("All", "Tümü"), T("PDF / Sidecar", "PDF"), T("Knowledge items", "Bilgi fişleri"), T("Abstracts & Notes", "Özet ve notlar") });
            _cmbSourceType.SelectedIndex = 0;
            filterFlow.Controls.Add(_cmbSourceType);

            filterFlow.Controls.Add(new Label
            {
                Text = T("Language:", "Dil:"),
                AutoSize = true,
                Margin = new Padding(0, 5, 4, 0),
            });

            _cmbLanguage = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 95,
                Margin = new Padding(0, 1, 12, 0),
            };
            _cmbLanguage.Items.AddRange(new object[] { T("All", "Tümü"), "tr", "en", "ar", "de" });
            _cmbLanguage.SelectedIndex = 0;
            filterFlow.Controls.Add(_cmbLanguage);

            filterFlow.Controls.Add(new Label
            {
                Text = T("Match:", "Eşleşme:"),
                AutoSize = true,
                Margin = new Padding(0, 5, 4, 0),
            });

            _cmbMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 118,
                Margin = new Padding(0, 1, 12, 0),
            };
            // Order must match SearchModes.
            _cmbMode.Items.AddRange(new object[] { T("Words + meaning", "Kelime + anlam"), T("Words only", "Yalnız kelime"), T("Meaning only", "Yalnız anlam") });
            _cmbMode.SelectedIndex = 0;
            filterFlow.Controls.Add(_cmbMode);

            _chkIncludeRefs = new CheckBox
            {
                Text = T("Include refs & appendix", "Kaynakça ve ekler dahil"),
                UseMnemonic = false,
                AutoSize = true,
                Checked = false,
                Margin = new Padding(0, 4, 12, 0),
            };
            filterFlow.Controls.Add(_chkIncludeRefs);

            filterFlow.Controls.Add(new Label
            {
                Text = T("Per ref:", "Eser başına:"),
                AutoSize = true,
                Margin = new Padding(0, 5, 4, 0),
            });

            _numPerRef = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 20,
                Value = 3,
                Width = 48,
                Margin = new Padding(0, 2, 12, 0),
            };
            filterFlow.Controls.Add(_numPerRef);

            filterFlow.Controls.Add(new Label
            {
                Text = T("Limit:", "En çok:"),
                AutoSize = true,
                Margin = new Padding(0, 5, 4, 0),
            });

            _numLimit = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 50,
                Value = 25,
                Width = 56,
                Margin = new Padding(0, 2, 0, 0),
            };
            filterFlow.Controls.Add(_numLimit);

            filterFlow.Controls.Add(new Label
            {
                Text = T("(';' separates queries)", "(birden çok arama için ';')"),
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(8, 5, 0, 0),
            });

            topPanel.Controls.Add(lblQuery, 0, 0);
            topPanel.Controls.Add(_txtQuery, 1, 0);
            topPanel.Controls.Add(_btnSearch, 2, 0);
            topPanel.Controls.Add(_btnIndexStatus, 3, 0);

            // 2. Bottom panel (actions + coverage bar)
            var bottomPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 68,
                Padding = new Padding(10, 6, 10, 8),
            };

            _lblCoverage = new Label
            {
                Dock = DockStyle.Top,
                Height = 20,
                Text = T("Enter a query (e.g. 'illiyet tazmin; causality; السببية') and press Search.",
                    "Aranacak kelimeleri yazıp Ara'ya basın (ör. 'illiyet tazmin; causality; السببية')."),
                ForeColor = SystemColors.ControlDarkDark,
                AutoEllipsis = true,
            };

            var actionPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
            };

            _btnGoToRef = new Button
            {
                Text = T("Open in Citavi", "Citavi'de aç"),
                UseVisualStyleBackColor = true,
                Width = 120,
                Height = 26,
                Location = new Point(0, 3),
                Enabled = false,
            };
            _btnGoToRef.Click += (s, e) => SelectSelectedReference();

            _btnCopyPassage = new Button
            {
                Text = T("Copy with Citation", "Atıfla kopyala"),
                UseVisualStyleBackColor = true,
                Width = 132,
                Height = 26,
                Location = new Point(128, 3),
                Enabled = false,
            };
            _btnCopyPassage.Click += (s, e) => CopySelectedPassage();

            _btnCreateKi = new Button
            {
                Text = T("Add as Knowledge Item", "Bilgi fişi olarak ekle"),
                UseVisualStyleBackColor = true,
                Width = 160,
                Height = 26,
                Location = new Point(268, 3),
                Enabled = false,
            };
            _btnCreateKi.Click += (s, e) => AddSelectedAsKnowledgeItem();

            _btnClose = new Button
            {
                Text = T("Close", "Kapat"),
                Width = 84,
                Dock = DockStyle.Right,
                UseVisualStyleBackColor = true,
            };
            _btnClose.Click += (s, e) => Close();

            actionPanel.Controls.Add(_btnGoToRef);
            actionPanel.Controls.Add(_btnCopyPassage);
            actionPanel.Controls.Add(_btnCreateKi);
            actionPanel.Controls.Add(_btnClose);

            bottomPanel.Controls.Add(actionPanel);
            bottomPanel.Controls.Add(_lblCoverage);

            // 3. SplitContainer (results list + passage preview)
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Panel1MinSize = 60,
                Panel2MinSize = 60,
                Padding = new Padding(10, 0, 10, 4),
            };
            // Keep the passage visible in a small window; once the user has moved the splitter, leave it alone.
            var splitterMovedByUser = false;
            split.SplitterMoving += (s, e) => splitterMovedByUser = true;
            split.SizeChanged += (s, e) =>
            {
                if (splitterMovedByUser) return;
                var distance = ListHeight(split.Height, split.Panel1MinSize, split.Panel2MinSize, split.SplitterWidth);
                if (distance > 0) split.SplitterDistance = distance;
            };

            _lstHits = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                MultiSelect = false,
            };
            _lstHits.Columns.Add(T("Score", "Puan"), 58, HorizontalAlignment.Right);
            _lstHits.Columns.Add(T("Reference", "Eser"), 220);
            _lstHits.Columns.Add(T("Page", "Sayfa"), 62, HorizontalAlignment.Center);
            _lstHits.Columns.Add(T("Source", "Kaynak"), 52, HorizontalAlignment.Center);
            _lstHits.Columns.Add(T("Section", "Bölüm"), 92);
            _lstHits.Columns.Add(T("Lang", "Dil"), 44, HorizontalAlignment.Center);
            _lstHits.Columns.Add(T("2nd", "İkincil"), T("2nd", "İkincil").Length > 3 ? 56 : 38, HorizontalAlignment.Center);
            _lstHits.Columns.Add(T("Snippet", "Metin"), 310);

            _lstHits.SelectedIndexChanged += (s, e) => OnHitSelected();
            _lstHits.DoubleClick += (s, e) => SelectSelectedReference();

            var previewPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 4, 0, 0),
            };

            _lblPassageHeader = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = T("Passage Preview", "Bulunan metin"),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                AutoEllipsis = true,
            };

            _txtPassage = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                DetectUrls = false,
            };

            previewPanel.Controls.Add(_txtPassage);
            previewPanel.Controls.Add(_lblPassageHeader);

            split.Panel1.Controls.Add(_lstHits);
            split.Panel2.Controls.Add(previewPanel);

            Controls.Add(split);
            Controls.Add(bottomPanel);
            Controls.Add(filterFlow);
            Controls.Add(topPanel); // docked outermost: added last

            AcceptButton = _btnSearch;
            if (_embedded)
            {
                // Lives inside a tab of Citavi's search window: no frame, and Esc belongs to that window.
                TopLevel = false;
                FormBorderStyle = FormBorderStyle.None;
                MinimumSize = Size.Empty;
                Dock = DockStyle.Fill;
                BackColor = SystemColors.Window; // like Citavi's own tabs
                _btnClose.Visible = false;
            }
            else
            {
                CancelButton = _btnClose;
            }

            Shown += (s, e) => _txtQuery.Focus();
        }

        /// <summary>Height of the result list above the passage, or 0 when there is no room for both.</summary>
        internal static int ListHeight(int height, int minList, int minPassage, int splitter)
        {
            var room = height - splitter;
            return room < minList + minPassage ? 0 : Math.Min(room - minPassage, Math.Max(minList, room * 55 / 100));
        }

        public static void ShowOrActivate(Form mainForm, string projectName)
        {
            if (mainForm == null || mainForm.IsDisposed)
            {
                return;
            }

            FulltextSearchDialog existing;
            if (OpenDialogs.TryGetValue(mainForm, out existing) && existing != null && !existing.IsDisposed)
            {
                if (existing.WindowState == FormWindowState.Minimized)
                {
                    existing.WindowState = FormWindowState.Normal;
                }
                existing.Activate();
                existing.FocusQuery();
                return;
            }

            var dlg = new FulltextSearchDialog(mainForm, projectName);
            OpenDialogs[mainForm] = dlg;
            dlg.FormClosed += (s, e) =>
            {
                dlg.StopPendingPdfNavigation();
                FulltextSearchDialog current;
                if (OpenDialogs.TryGetValue(mainForm, out current) && ReferenceEquals(current, dlg))
                {
                    OpenDialogs.Remove(mainForm);
                }
            };

            dlg.Show(mainForm);
        }

        /// <summary>The same search screen without a window frame, for a tab in Citavi's own search window.</summary>
        internal static FulltextSearchDialog CreateEmbedded(Form mainForm, string projectName)
        {
            var dlg = new FulltextSearchDialog(mainForm, projectName, embedded: true);
            dlg.Disposed += (s, e) => dlg.StopPendingPdfNavigation();
            return dlg;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Citavi's search window would otherwise apply these keys to its own (hidden) result grid.
            if (_embedded && IsOwnKey(keyData)) return false;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessKeyPreview(ref Message m)
        {
            // Citavi's window previews keys for its own (hidden) grids. Only Esc is meant for it.
            if (_embedded && (Keys)m.WParam.ToInt64() != Keys.Escape) return false;
            return base.ProcessKeyPreview(ref m);
        }

        /// <summary>Keys that the controls of the embedded screen handle themselves.</summary>
        internal static bool IsOwnKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Enter:
                case Keys.Delete:
                case Keys.Control | Keys.A:
                case Keys.Control | Keys.C:
                case Keys.Control | Keys.V:
                case Keys.Control | Keys.X:
                case Keys.Control | Keys.Z:
                    return true;
                default:
                    return false;
            }
        }

        internal void FocusQuery()
        {
            _txtQuery.Focus();
            _txtQuery.SelectAll();
        }

        private static readonly string[] SearchModes = { "auto", "lexical", "semantic" };

        private void RunSearchAsync()
        {
            var rawQuery = (_txtQuery.Text ?? "").Trim();
            if (rawQuery.Length == 0)
            {
                MessageBox.Show(this, T("Enter at least one search term.", "En az bir kelime yazın."), "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _txtQuery.Focus();
                return;
            }

            var queries = rawQuery
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(q => q.Trim())
                .Where(q => q.Length > 0)
                .ToArray();

            if (queries.Length == 0)
            {
                queries = new[] { rawQuery };
            }

            string[] sourceTypes;
            switch (_cmbSourceType.SelectedIndex)
            {
                case 1:
                    sourceTypes = new[] { "page" };
                    break;
                case 2:
                    sourceTypes = new[] { "knowledge" };
                    break;
                case 3:
                    sourceTypes = new[] { "abstract", "note" };
                    break;
                default:
                    sourceTypes = null;
                    break;
            }

            string[] sections = _chkIncludeRefs.Checked
                ? new[] { "main", "knowledge", "abstract", "front", "references", "appendix" }
                : null;

            var language = _cmbLanguage.SelectedIndex <= 0 ? null : _cmbLanguage.SelectedItem as string;
            var perRefLimit = (int)_numPerRef.Value;
            var limit = (int)_numLimit.Value;

            var gen = Interlocked.Increment(ref _searchGeneration);
            _currentQueryTerms = ExtractQueryTerms(queries);

            SetBusyState(true, T("Searching fulltext index...", "Tam metin dizininde aranıyor..."));
            ClearSelectionAndPreview();

            var body = new
            {
                project = _projectName,
                queries = queries,
                sourceTypes = sourceTypes,
                sections = sections,
                language = language,
                mode = SearchModes[Math.Max(0, _cmbMode.SelectedIndex)],
                limit = limit,
                perReferenceLimit = perRefLimit,
                context = 0,
            };

            Task.Run(() =>
            {
                try
                {
                    var result = IndexProcessClient.PostJson("/index/search", body) as JObject;
                    MarshalToUi(() =>
                    {
                        if (gen != Interlocked.Read(ref _searchGeneration))
                        {
                            return;
                        }
                        ApplySearchResult(result);
                    });
                }
                catch (Exception ex)
                {
                    MarshalToUi(() =>
                    {
                        if (gen != Interlocked.Read(ref _searchGeneration))
                        {
                            return;
                        }
                        var message = Explain(ex.Message);
                        SetBusyState(false, T("Search failed: ", "Arama yapılamadı: ") + message);
                        MessageBox.Show(this, message, "Citavi MCP - Fulltext Search", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
        }

        /// <summary>Tells the person what to click where the message of the index process names an MCP tool.</summary>
        private static string Explain(string message)
        {
            if (message.StartsWith("No fulltext index exists", StringComparison.Ordinal))
                return T("This project has no fulltext index yet. Select references in Citavi and choose Tools > Citavi MCP > Fulltext Index > Index Selected Reference(s).",
                    "Bu projenin tam metin dizini henüz yok. Citavi'de eserleri seçip Tools > Citavi MCP > Fulltext Index > Index Selected Reference(s) komutunu verin.");
            if (message.StartsWith("No passage is embedded yet", StringComparison.Ordinal) || message.StartsWith("Semantic search is switched off", StringComparison.Ordinal))
                return T("Search by meaning is not set up for this project yet. Choose \"Words only\" or \"Words + meaning\".",
                    "Bu projede anlama göre arama henüz kurulmadı. \"Yalnız kelime\" ya da \"Kelime + anlam\" seçin.");
            return message;
        }

        private void ApplySearchResult(JObject result)
        {
            _lstHits.BeginUpdate();
            _lstHits.Items.Clear();
            _currentHits.Clear();

            if (result != null)
            {
                var hits = result["hits"] as JArray;
                if (hits != null)
                {
                    foreach (var token in hits.OfType<JObject>())
                    {
                        var chunkId = (string)token["chunkId"] ?? "";
                        var hit = new SearchHitItem
                        {
                            ChunkId = chunkId,
                            ReferenceId = (string)token["referenceId"] ?? "",
                            LocationId = ExtractLocationIdFromChunkId(chunkId),
                            ShortCitation = (string)token["shortCitation"] ?? "",
                            PdfPage = (int?)token["pdfPage"] ?? 0,
                            PrintedPage = (string)token["printedPage"] ?? "",
                            Section = (string)token["section"] ?? "",
                            Language = (string)token["language"] ?? "",
                            TextSource = (string)token["textSource"] ?? "",
                            SourceType = (string)token["sourceType"] ?? "",
                            Score = (double?)token["score"] ?? 0.0,
                            MatchedBy = (string)token["matchedBy"] ?? "",
                            Text = (string)token["text"] ?? "",
                            SecondaryClaim = (bool?)token["secondaryClaim"] ?? false,
                        };
                        _currentHits.Add(hit);

                        var pageDisplay = FormatPageShort(hit.PrintedPage, hit.PdfPage, hit.SourceType);
                        var snippet = NormalizeSnippet(hit.Text);
                        string srcDisplay;
                        switch ((hit.SourceType ?? "").ToLowerInvariant())
                        {
                            case "page":
                                srcDisplay = string.IsNullOrEmpty(hit.TextSource) ? "pdf" : hit.TextSource;
                                break;
                            case "knowledge":
                                srcDisplay = "ki";
                                break;
                            case "abstract":
                                srcDisplay = "abstract";
                                break;
                            case "note":
                                srcDisplay = "note";
                                break;
                            default:
                                srcDisplay = hit.SourceType;
                                break;
                        }

                        var item = new ListViewItem(hit.Score.ToString("0.00"))
                        {
                            Tag = hit,
                        };
                        item.SubItems.Add(hit.ShortCitation);
                        item.SubItems.Add(pageDisplay);
                        item.SubItems.Add(srcDisplay);
                        item.SubItems.Add(hit.Section);
                        item.SubItems.Add(hit.Language);
                        item.SubItems.Add(hit.SecondaryClaim ? "yes" : "");
                        item.SubItems.Add(snippet);
                        _lstHits.Items.Add(item);
                    }
                }
            }

            _lstHits.EndUpdate();

            var coverageText = FormatCoverage(result, _currentHits.Count);
            SetBusyState(false, coverageText);

            if (_lstHits.Items.Count > 0)
            {
                _lstHits.Items[0].Selected = true;
                _lstHits.Items[0].Focused = true;
            }
            else
            {
                _lblPassageHeader.Text = T("Passage Preview", "Bulunan metin");
                _txtPassage.Clear();
                _txtPassage.RightToLeft = RightToLeft.No;
                _txtPassage.Text = T("No matching passages found.", "Eşleşen metin bulunamadı.");
            }
        }

        private void OnHitSelected()
        {
            if (_lstHits.SelectedItems.Count == 0)
            {
                ClearSelectionAndPreview();
                return;
            }

            var hit = _lstHits.SelectedItems[0].Tag as SearchHitItem;
            if (hit == null)
            {
                ClearSelectionAndPreview();
                return;
            }

            _selectedHit = hit;
            _selectedFullText = hit.Text;
            _selectedShortCitation = hit.ShortCitation;
            UpdateActionButtons();

            RenderPassage(hit.ShortCitation, hit.Section, hit.PrintedPage, hit.PdfPage, hit.SourceType, hit.Language, hit.SecondaryClaim,
                null, hit.Text, null);

            var gen = Interlocked.Increment(ref _passageGeneration);
            if (string.IsNullOrEmpty(hit.ChunkId))
            {
                return;
            }

            var reqBody = new
            {
                project = _projectName,
                chunkId = hit.ChunkId,
                window = 1,
            };

            Task.Run(() =>
            {
                try
                {
                    var resp = IndexProcessClient.PostJson("/index/passage", reqBody) as JObject;
                    MarshalToUi(() =>
                    {
                        if (gen != Interlocked.Read(ref _passageGeneration))
                        {
                            return;
                        }
                        if (resp == null || _selectedHit == null || _selectedHit.ChunkId != hit.ChunkId)
                        {
                            return;
                        }

                        var chunkObj = resp["chunk"] as JObject;
                        var locId = (string)chunkObj?["locationId"];
                        if (!string.IsNullOrEmpty(locId)) hit.LocationId = locId;
                        var shortCitation = (string)resp["shortCitation"] ?? hit.ShortCitation;
                        var text = (string)chunkObj?["text"] ?? hit.Text;
                        var lang = (string)chunkObj?["language"] ?? hit.Language;
                        var section = (string)chunkObj?["section"] ?? hit.Section;
                        var printed = (string)chunkObj?["printedPage"] ?? hit.PrintedPage;
                        var pdfPage = (int?)chunkObj?["pdfPage"] ?? hit.PdfPage;
                        var srcType = (string)chunkObj?["sourceType"] ?? hit.SourceType;
                        var secClaim = (bool?)chunkObj?["secondaryClaim"] ?? hit.SecondaryClaim;

                        var beforeArr = ExtractContextTexts(resp["before"] as JArray);
                        var afterArr = ExtractContextTexts(resp["after"] as JArray);

                        _selectedFullText = text;
                        _selectedShortCitation = shortCitation;

                        RenderPassage(shortCitation, section, printed, pdfPage, srcType, lang, secClaim, beforeArr, text, afterArr);
                    });
                }
                catch
                {
                    // Keep the hit snippet already displayed if passage lookup fails.
                }
            });
        }

        private void RenderPassage(
            string shortCitation,
            string section,
            string printedPage,
            int pdfPage,
            string sourceType,
            string language,
            bool secondaryClaim,
            List<string> beforeTexts,
            string mainText,
            List<string> afterTexts)
        {
            var pageLabel = FormatPageLong(printedPage, pdfPage, sourceType);
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(shortCitation)) parts.Add(shortCitation);
            if (!string.IsNullOrEmpty(pageLabel)) parts.Add(pageLabel);
            if (!string.IsNullOrEmpty(section)) parts.Add(section);
            if (secondaryClaim) parts.Add("[Secondary Claim]");
            _lblPassageHeader.Text = parts.Count > 0 ? string.Join("  |  ", parts) : "Passage Preview";

            _txtPassage.SuspendLayout();
            _txtPassage.Clear();
            _txtPassage.RightToLeft = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase)
                ? RightToLeft.Yes
                : RightToLeft.No;

            if (beforeTexts != null && beforeTexts.Count > 0)
            {
                AppendColoredSegment(string.Join("\n\n", beforeTexts) + "\n\n", Color.Gray, false);
            }

            var mainStart = _txtPassage.TextLength;
            AppendColoredSegment(mainText ?? "", SystemColors.WindowText, true);
            var mainLen = _txtPassage.TextLength - mainStart;

            if (afterTexts != null && afterTexts.Count > 0)
            {
                AppendColoredSegment("\n\n" + string.Join("\n\n", afterTexts), Color.Gray, false);
            }

            if (mainLen > 0 && _currentQueryTerms != null && _currentQueryTerms.Length > 0)
            {
                var full = _txtPassage.Text;
                var highlightBack = Color.FromArgb(255, 245, 157);
                foreach (var term in _currentQueryTerms)
                {
                    if (string.IsNullOrEmpty(term)) continue;
                    var searchFrom = mainStart;
                    var limitEnd = mainStart + mainLen;
                    while (searchFrom < limitEnd)
                    {
                        var idx = full.IndexOf(term, searchFrom, limitEnd - searchFrom, StringComparison.CurrentCultureIgnoreCase);
                        if (idx < 0) break;
                        _txtPassage.Select(idx, term.Length);
                        _txtPassage.SelectionBackColor = highlightBack;
                        searchFrom = idx + term.Length;
                    }
                }
            }

            _txtPassage.Select(mainStart, 0);
            _txtPassage.ScrollToCaret();
            _txtPassage.ResumeLayout();
        }

        private void AppendColoredSegment(string text, Color color, bool boldPrefixMarker)
        {
            if (string.IsNullOrEmpty(text)) return;
            var start = _txtPassage.TextLength;
            _txtPassage.AppendText(text);
            _txtPassage.Select(start, _txtPassage.TextLength - start);
            _txtPassage.SelectionColor = color;
            _txtPassage.SelectionBackColor = _txtPassage.BackColor;
            if (boldPrefixMarker)
            {
                _txtPassage.SelectionFont = _txtPassage.Font;
            }
        }

        private void SelectSelectedReference()
        {
            if (_selectedHit == null || string.IsNullOrEmpty(_selectedHit.ReferenceId))
            {
                return;
            }

            StopPendingPdfNavigation();

            try
            {
                var reference = FindReferenceById(_selectedHit.ReferenceId);
                if (reference == null)
                {
                    MessageBox.Show(this, "Reference not found in the active Citavi project.", "Citavi MCP",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                SetEnumProp(_mainForm, "ActiveWorkspace", "ReferenceEditor");
                if (!SetPropIfWritable(_mainForm, "ActiveReference", reference))
                {
                    MessageBox.Show(this, "Unable to set ActiveReference on Citavi MainForm.", "Citavi MCP",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var srcType = (_selectedHit.SourceType ?? "").ToLowerInvariant();
                if (srcType == "page")
                {
                    var location = ResolvePdfLocation(reference, _selectedHit.LocationId);
                    SetEnumProp(_mainForm, "ActiveRightPaneTab", "Preview");
                    if (location != null)
                    {
                        ShowLocationPreview(_mainForm, location);
                        if (_selectedHit.PdfPage > 0)
                        {
                            SchedulePdfPageAndHighlight(
                                location,
                                _selectedHit.PdfPage,
                                _selectedFullText ?? _selectedHit.Text,
                                _currentQueryTerms);
                        }
                        else
                        {
                            _lblCoverage.Text = "Opened PDF in Citavi preview: " + _selectedHit.ShortCitation;
                        }
                    }
                    else
                    {
                        _lblCoverage.Text = "Selected reference in Citavi (PDF attachment not found locally).";
                    }
                }
                else if (srcType == "knowledge")
                {
                    SetEnumProp(_mainForm, "ActiveReferenceEditorTabPage", "Quotations");
                    var ki = FindKnowledgeItemInReference(reference, _selectedHit.ChunkId);
                    if (ki != null)
                    {
                        SetPropIfWritable(_mainForm, "ActiveKnowledgeItem", ki);
                        if (HasLinkedPdfAnnotation(ki))
                        {
                            SetEnumProp(_mainForm, "ActiveRightPaneTab", "Preview");
                            var preview = Cv.Get(_mainForm, "PreviewControl");
                            if (preview != null)
                            {
                                InvokeAny(preview, "ShowPdfLinkAsync", _mainForm, ki);
                            }
                            _lblCoverage.Text = "Opened linked PDF highlight for Knowledge Item.";
                        }
                        else
                        {
                            _lblCoverage.Text = "Selected Knowledge Item in Citavi.";
                        }
                    }
                    else
                    {
                        _lblCoverage.Text = "Selected reference in Quotations tab.";
                    }
                }
                else if (srcType == "abstract" || srcType == "note")
                {
                    SetEnumProp(_mainForm, "ActiveReferenceEditorTabPage", "Content");
                    _lblCoverage.Text = "Opened reference Content tab in Citavi.";
                }

                if (_mainForm.WindowState == FormWindowState.Minimized)
                {
                    _mainForm.WindowState = FormWindowState.Normal;
                }
                _mainForm.Activate();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open result in Citavi: " + ex.Message, "Citavi MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void StopPendingPdfNavigation()
        {
            if (_pdfNavTimer != null)
            {
                try
                {
                    _pdfNavTimer.Stop();
                    _pdfNavTimer.Dispose();
                }
                catch
                {
                    // Ignore timer disposal errors.
                }
                _pdfNavTimer = null;
            }
        }

        private void SchedulePdfPageAndHighlight(object targetLocation, int targetPage, string passageText, string[] queryTerms)
        {
            var targetLocId = Cv.Get(targetLocation, "Id")?.ToString();
            var ticks = 0;
            _lblCoverage.Text = string.Format("Opening PDF page {0} in Citavi...", targetPage);

            _pdfNavTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _pdfNavTimer.Tick += (s, e) =>
            {
                ticks++;
                if (_mainForm == null || _mainForm.IsDisposed || IsDisposed || ticks > 40)
                {
                    StopPendingPdfNavigation();
                    if (!IsDisposed && ticks > 40)
                    {
                        _lblCoverage.Text = string.Format("Timed out waiting for PDF preview (page {0}).", targetPage);
                    }
                    return;
                }

                try
                {
                    var preview = Cv.Get(_mainForm, "PreviewControl");
                    var pvc = GetPropAny(preview, "PdfViewControl");
                    var isOpen = pvc != null && Equals(Cv.Get(pvc, "IsDocumentOpen"), true);
                    var loadedLocId = pvc != null ? Cv.Get(Cv.Get(pvc, "Location"), "Id")?.ToString() : null;
                    var pageCount = pvc != null ? Convert.ToInt32(Cv.Get(pvc, "PageCount") ?? 0) : 0;

                    if (!isOpen || pageCount <= 0 ||
                        (!string.IsNullOrEmpty(targetLocId) && !string.Equals(loadedLocId, targetLocId, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (ticks == 3 || ticks == 10)
                        {
                            ShowLocationPreview(_mainForm, targetLocation);
                        }
                        return;
                    }

                    StopPendingPdfNavigation();
                    var clampedPage = Math.Max(1, Math.Min(targetPage, pageCount));
                    NavigateAndHighlightInPdf(pvc, clampedPage, passageText, queryTerms);
                }
                catch (Exception ex)
                {
                    StopPendingPdfNavigation();
                    BridgeLog.Write("PDF navigation timer error: " + ex);
                }
            };
            _pdfNavTimer.Start();
        }

        private void NavigateAndHighlightInPdf(object pvc, int page, string passageText, string[] queryTerms)
        {
            try
            {
                SetPropIfWritable(pvc, "CurrentPage", page);
                var viewer = GetPropAny(pvc, "Viewer");
                if (viewer == null)
                {
                    _lblCoverage.Text = string.Format("Opened PDF at page {0}.", page);
                    return;
                }

                Cv.Call(viewer, "SetCurrentPage", page);

                var docType = Cv.FindType("pdftron.PDF.PDFDoc");
                var searchType = Cv.FindType("pdftron.PDF.TextSearch");
                var hltsType = Cv.FindType("pdftron.PDF.Highlights");
                if (docType == null || searchType == null || hltsType == null)
                {
                    _lblCoverage.Text = string.Format("Opened PDF at page {0}.", page);
                    return;
                }

                var runMethod = searchType.GetMethod("Run", BindingFlags.Public | BindingFlags.Instance);
                if (runMethod == null)
                {
                    _lblCoverage.Text = string.Format("Opened PDF at page {0}.", page);
                    return;
                }

                List<string> tier1Phrases;
                List<string> tier2Terms;
                List<string> tier3Openers;
                BuildPdfSearchCandidates(passageText, queryTerms, out tier1Phrases, out tier2Terms, out tier3Openers);

                object combinedHlts = null;
                var matchedRects = new List<double[]>();
                var matchedCount = 0;
                var locked = false;

                try
                {
                    Cv.Call(viewer, "DocLockRead");
                    locked = true;
                    var doc = Cv.Call(viewer, "GetDoc");
                    if (doc != null)
                    {
                        foreach (var pattern in tier1Phrases)
                        {
                            var found = RunPageTextSearch(doc, searchType, hltsType, runMethod, pattern, page, 1,
                                ref combinedHlts, matchedRects);
                            if (found > 0)
                            {
                                matchedCount += found;
                                break;
                            }
                        }

                        if (matchedCount == 0 && tier2Terms.Count > 0)
                        {
                            foreach (var term in tier2Terms)
                            {
                                var remaining = 10 - matchedCount;
                                if (remaining <= 0) break;
                                matchedCount += RunPageTextSearch(doc, searchType, hltsType, runMethod, term, page, remaining,
                                    ref combinedHlts, matchedRects);
                            }
                        }

                        // PDFTron's search misses most Arabic text that its text extraction reads correctly.
                        if (matchedCount == 0)
                        {
                            var words = PdfHighlights.ReadWords(doc, page);
                            var found = PassageLocator.LocateTerms(words, queryTerms, 10);
                            matchedCount = found.Count;
                            foreach (var word in found)
                            {
                                matchedRects.AddRange(PassageLocator.LineRectangles(new[] { word }));
                            }

                            // Found by meaning: none of the search words is on the page, so mark the passage itself.
                            if (matchedCount == 0)
                            {
                                foreach (var passage in PassageLocator.Locate(words, passageText).Take(1))
                                {
                                    matchedCount++;
                                    matchedRects.AddRange(PassageLocator.LineRectangles(passage));
                                }
                            }
                        }

                        if (matchedCount == 0)
                        {
                            foreach (var opener in tier3Openers)
                            {
                                var found = RunPageTextSearch(doc, searchType, hltsType, runMethod, opener, page, 1,
                                    ref combinedHlts, matchedRects);
                                if (found > 0)
                                {
                                    matchedCount += found;
                                    break;
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (locked)
                    {
                        try { Cv.Call(viewer, "DocUnlockRead"); } catch { /* ignore */ }
                    }
                }

                if (matchedRects.Count > 0)
                {
                    ScrollToPageRectWithoutZoom(viewer, page, matchedRects[0]);

                    var yellowOk = TryShowYellowSearchHighlights(pvc, page, matchedRects);
                    Cv.Call(viewer, "ClearSelection");
                    if (!yellowOk && combinedHlts != null)
                    {
                        var selectMethod = viewer.GetType().GetMethod("Select", new[] { hltsType });
                        if (selectMethod != null)
                        {
                            selectMethod.Invoke(viewer, new[] { combinedHlts });
                        }
                        else
                        {
                            Cv.Call(viewer, "Select", combinedHlts);
                        }
                    }

                    _lblCoverage.Text = string.Format("Opened PDF page {0} and highlighted {1} match(es).", page, matchedCount);
                    BridgeLog.Write(string.Format("Fulltext navigation: page={0}, highlighted={1}, rects={2}, yellow={3}",
                        page, matchedCount, matchedRects.Count, yellowOk));
                }
                else
                {
                    _lblCoverage.Text = string.Format("Opened PDF page {0} (no selectable text match on PDF page).", page);
                    BridgeLog.Write(string.Format("Fulltext navigation: page={0}, no PDF text match", page));
                }
            }
            catch (Exception ex)
            {
                BridgeLog.Write("NavigateAndHighlightInPdf failed: " + ex);
                _lblCoverage.Text = string.Format("Opened PDF page {0} (highlight failed: {1}).", page, ex.Message);
            }
        }

        private static bool TryShowYellowSearchHighlights(object pvc, int page, List<double[]> rects)
        {
            if (pvc == null || rects == null || rects.Count == 0) return false;
            try
            {
                var viewer = GetPropAny(pvc, "Viewer");
                var toolsLayer = GetFieldAny(pvc, "ToolsLayer");
                if (viewer == null || toolsLayer == null) return false;

                var state = ActivePdfHighlights.GetOrCreateValue(pvc);
                state.PdfViewControl = pvc;
                state.Viewer = viewer;
                state.ToolsLayer = toolsLayer;
                state.Page = page;
                state.Rects = new List<double[]>(rects);

                if (!state.Hooked)
                {
                    state.Hooked = true;
                    HookPdfHighlightRefreshEvents(pvc, viewer, state);
                }

                var ok = RenderYellowRectsOnLayer(viewer, toolsLayer, page, state.Rects, true);
                if (ok)
                {
                    var deferredTimer = new System.Windows.Forms.Timer { Interval = 150 };
                    deferredTimer.Tick += (s, e) =>
                    {
                        deferredTimer.Stop();
                        deferredTimer.Dispose();
                        if (state.Rects != null && state.Rects.Count > 0)
                        {
                            RenderYellowRectsOnLayer(state.Viewer, state.ToolsLayer, state.Page, state.Rects, false);
                        }
                    };
                    deferredTimer.Start();
                }

                return ok;
            }
            catch (Exception ex)
            {
                BridgeLog.Write("TryShowYellowSearchHighlights failed: " + ex);
                return false;
            }
        }

        private static void HookPdfHighlightRefreshEvents(object pvc, object viewer, PdfYellowHighlightState state)
        {
            try
            {
                Action onRelayout = () =>
                {
                    if (state.Rects != null && state.Rects.Count > 0)
                    {
                        RenderYellowRectsOnLayer(state.Viewer, state.ToolsLayer, state.Page, state.Rects, false);
                    }
                };
                Action onDocChanged = () =>
                {
                    state.Rects = null;
                    ClearYellowRectsOnLayer(state.ToolsLayer);
                };

                AttachActionEvent(pvc, "ZoomChanged", onRelayout);
                AttachActionEvent(pvc, "ViewerSizeChanged", onRelayout);
                AttachActionEvent(pvc, "DocumentChanged", onDocChanged);

                AttachActionEvent(viewer, "CurrentScrollChanged", onRelayout);
                AttachActionEvent(viewer, "CurrentZoomChanged", onRelayout);
                AttachActionEvent(viewer, "LayoutChanged", onRelayout);
            }
            catch (Exception ex)
            {
                BridgeLog.Write("HookPdfHighlightRefreshEvents failed: " + ex.Message);
            }
        }

        private static void AttachActionEvent(object target, string eventName, Action callback)
        {
            if (target == null || callback == null) return;
            var ev = target.GetType().GetEvent(eventName, BindingFlags.Public | BindingFlags.Instance);
            if (ev == null) return;
            var invoke = ev.EventHandlerType.GetMethod("Invoke");
            if (invoke == null) return;
            var paramExprs = invoke.GetParameters()
                .Select(p => Expression.Parameter(p.ParameterType, p.Name))
                .ToArray();
            var callExpr = Expression.Invoke(Expression.Constant(callback));
            var del = Expression.Lambda(ev.EventHandlerType, callExpr, paramExprs).Compile();
            ev.AddEventHandler(target, del);
        }

        private static void ClearYellowRectsOnLayer(object toolsLayer)
        {
            if (toolsLayer == null) return;
            try
            {
                var children = Cv.Get(toolsLayer, "Children");
                if (children == null) return;

                var toRemove = new List<object>();
                foreach (var child in Cv.Items(children))
                {
                    if (Equals(Cv.Get(child, "Tag"), SearchHighlightTag))
                    {
                        toRemove.Add(child);
                    }
                }
                if (toRemove.Count == 0) return;

                var uiElementType = Cv.FindType("System.Windows.UIElement");
                var removeMethod = uiElementType != null
                    ? children.GetType().GetMethod("Remove", new[] { uiElementType })
                    : children.GetType().GetMethod("Remove", BindingFlags.Public | BindingFlags.Instance);

                foreach (var old in toRemove)
                {
                    if (removeMethod != null) removeMethod.Invoke(children, new[] { old });
                    else Cv.Call(children, "Remove", old);
                }
            }
            catch (Exception ex)
            {
                BridgeLog.Write("ClearYellowRectsOnLayer failed: " + ex.Message);
            }
        }

        private static bool RenderYellowRectsOnLayer(object viewer, object toolsLayer, int page, List<double[]> rects, bool logFirst)
        {
            if (viewer == null || toolsLayer == null || rects == null || rects.Count == 0) return false;
            try
            {
                var children = Cv.Get(toolsLayer, "Children");
                if (children == null) return false;

                ClearYellowRectsOnLayer(toolsLayer);

                var rectShapeType = Cv.FindType("System.Windows.Shapes.Rectangle");
                var canvasType = Cv.FindType("System.Windows.Controls.Canvas");
                var panelType = Cv.FindType("System.Windows.Controls.Panel");
                var uiElementType = Cv.FindType("System.Windows.UIElement");
                var wpfPointType = Cv.FindType("System.Windows.Point");
                var colorType = Cv.FindType("System.Windows.Media.Color");
                var brushType = Cv.FindType("System.Windows.Media.SolidColorBrush");
                if (rectShapeType == null || canvasType == null || panelType == null || uiElementType == null ||
                    wpfPointType == null || colorType == null || brushType == null)
                {
                    return false;
                }

                var convMethod = viewer.GetType().GetMethod("ConvPagePtToScreenPt", BindingFlags.Public | BindingFlags.Instance);
                var fromArgb = colorType.GetMethod("FromArgb", new[] { typeof(byte), typeof(byte), typeof(byte), typeof(byte) });
                var setLeft = canvasType.GetMethod("SetLeft", new[] { uiElementType, typeof(double) });
                var setTop = canvasType.GetMethod("SetTop", new[] { uiElementType, typeof(double) });
                var setZIndex = panelType.GetMethod("SetZIndex", new[] { uiElementType, typeof(int) });
                var addMethod = children.GetType().GetMethod("Add", new[] { uiElementType });

                if (convMethod == null || fromArgb == null || setLeft == null || setTop == null || setZIndex == null || addMethod == null)
                {
                    return false;
                }

                double ox = 0.0, oy = 0.0;
                var translateMethod = viewer.GetType().GetMethod("TranslatePoint", new[] { wpfPointType, uiElementType });
                if (translateMethod != null)
                {
                    var zeroPt = Activator.CreateInstance(wpfPointType, 0.0, 0.0);
                    var translated = translateMethod.Invoke(viewer, new[] { zeroPt, toolsLayer });
                    if (translated != null)
                    {
                        ox = Convert.ToDouble(Cv.Get(translated, "X") ?? 0.0);
                        oy = Convert.ToDouble(Cv.Get(translated, "Y") ?? 0.0);
                    }
                }

                var viewerWidth = Convert.ToDouble(Cv.Get(viewer, "ActualWidth") ?? 0.0);
                var viewerHeight = Convert.ToDouble(Cv.Get(viewer, "ActualHeight") ?? 0.0);

                var fillColor = fromArgb.Invoke(null, new object[] { (byte)115, (byte)255, (byte)230, (byte)0 });
                var strokeColor = fromArgb.Invoke(null, new object[] { (byte)215, (byte)230, (byte)150, (byte)0 });
                var fillBrush = Activator.CreateInstance(brushType, fillColor);
                var strokeBrush = Activator.CreateInstance(brushType, strokeColor);

                var added = 0;
                double firstLeft = 0, firstTop = 0, firstW = 0, firstH = 0;

                foreach (var r in rects)
                {
                    if (r == null || r.Length < 4) continue;

                    var c1 = new object[] { r[0], r[1], page };
                    var c2 = new object[] { r[2], r[1], page };
                    var c3 = new object[] { r[0], r[3], page };
                    var c4 = new object[] { r[2], r[3], page };
                    convMethod.Invoke(viewer, c1);
                    convMethod.Invoke(viewer, c2);
                    convMethod.Invoke(viewer, c3);
                    convMethod.Invoke(viewer, c4);

                    var x1 = Convert.ToDouble(c1[0]);
                    var y1 = Convert.ToDouble(c1[1]);
                    var x2 = Convert.ToDouble(c2[0]);
                    var y2 = Convert.ToDouble(c2[1]);
                    var x3 = Convert.ToDouble(c3[0]);
                    var y3 = Convert.ToDouble(c3[1]);
                    var x4 = Convert.ToDouble(c4[0]);
                    var y4 = Convert.ToDouble(c4[1]);

                    var minSX = Math.Min(Math.Min(x1, x2), Math.Min(x3, x4));
                    var maxSX = Math.Max(Math.Max(x1, x2), Math.Max(x3, x4));
                    var minSY = Math.Min(Math.Min(y1, y2), Math.Min(y3, y4));
                    var maxSY = Math.Max(Math.Max(y1, y2), Math.Max(y3, y4));

                    if (viewerWidth > 0 && viewerHeight > 0)
                    {
                        if (maxSX < 0 || minSX > viewerWidth || maxSY < 0 || minSY > viewerHeight)
                        {
                            continue;
                        }
                    }

                    var padLeft = minSX - 1.5;
                    var padTop = minSY - 1.0;
                    var padRight = maxSX + 1.5;
                    var padBottom = maxSY + 1.0;

                    var clipLeft = viewerWidth > 0 ? Math.Max(0.0, Math.Min(viewerWidth, padLeft)) : padLeft;
                    var clipRight = viewerWidth > 0 ? Math.Max(0.0, Math.Min(viewerWidth, padRight)) : padRight;
                    var clipTop = viewerHeight > 0 ? Math.Max(0.0, Math.Min(viewerHeight, padTop)) : padTop;
                    var clipBottom = viewerHeight > 0 ? Math.Max(0.0, Math.Min(viewerHeight, padBottom)) : padBottom;

                    var left = clipLeft + ox;
                    var top = clipTop + oy;
                    var width = Math.Max(4.0, clipRight - clipLeft);
                    var height = Math.Max(4.0, clipBottom - clipTop);

                    var rect = Activator.CreateInstance(rectShapeType);
                    SetPropIfWritable(rect, "Width", width);
                    SetPropIfWritable(rect, "Height", height);
                    SetPropIfWritable(rect, "Fill", fillBrush);
                    SetPropIfWritable(rect, "Stroke", strokeBrush);
                    SetPropIfWritable(rect, "StrokeThickness", 1.5);
                    SetPropIfWritable(rect, "RadiusX", 2.0);
                    SetPropIfWritable(rect, "RadiusY", 2.0);
                    SetPropIfWritable(rect, "IsHitTestVisible", false);
                    SetPropIfWritable(rect, "Tag", SearchHighlightTag);

                    setLeft.Invoke(null, new object[] { rect, left });
                    setTop.Invoke(null, new object[] { rect, top });
                    setZIndex.Invoke(null, new object[] { rect, 1000 });
                    addMethod.Invoke(children, new[] { rect });

                    if (added == 0)
                    {
                        firstLeft = left;
                        firstTop = top;
                        firstW = width;
                        firstH = height;
                    }
                    added++;
                }

                if (logFirst && added > 0)
                {
                    BridgeLog.Write(string.Format(
                        "Yellow ToolsLayer highlight: added={0}, origin=({1:0.0},{2:0.0}), viewer=({3:0.0}x{4:0.0}), first=({5:0.0},{6:0.0},{7:0.0}x{8:0.0})",
                        added, ox, oy, viewerWidth, viewerHeight, firstLeft, firstTop, firstW, firstH));
                }

                return true;
            }
            catch (Exception ex)
            {
                BridgeLog.Write("RenderYellowRectsOnLayer failed: " + ex);
                return false;
            }
        }

        private static void ScrollToPageRectWithoutZoom(object viewer, int page, double[] pageRect)
        {
            try
            {
                var convMethod = viewer.GetType().GetMethod("ConvPagePtToScreenPt", BindingFlags.Public | BindingFlags.Instance);
                if (convMethod == null) return;

                var midX = (pageRect[0] + pageRect[2]) * 0.5;
                var midY = (pageRect[1] + pageRect[3]) * 0.5;
                var convArgs = new object[] { midX, midY, page };
                convMethod.Invoke(viewer, convArgs);

                var screenY = Convert.ToDouble(convArgs[1]);
                var viewportHeight = Convert.ToDouble(Cv.Get(viewer, "ActualHeight") ?? 0.0);
                var targetScreenY = viewportHeight > 40.0 ? viewportHeight * 0.35 : 150.0;
                var currentV = Convert.ToDouble(Cv.Call(viewer, "GetVScrollPos") ?? 0.0);
                var targetV = Math.Max(0.0, currentV + (screenY - targetScreenY));
                Cv.Call(viewer, "SetVScrollPos", targetV);
            }
            catch (Exception ex)
            {
                BridgeLog.Write("ScrollToPageRectWithoutZoom failed: " + ex.Message);
            }
        }

        private static int RunPageTextSearch(
            object doc,
            Type searchType,
            Type hltsType,
            MethodInfo runMethod,
            string pattern,
            int page,
            int maxMatches,
            ref object combinedHlts,
            List<double[]> matchedRects)
        {
            if (string.IsNullOrWhiteSpace(pattern) || maxMatches <= 0) return 0;

            const int ModeHighlight = 32;
            const int ModeAmbientString = 64;
            var search = Activator.CreateInstance(searchType);
            Cv.Call(search, "Begin", doc, pattern, ModeHighlight | ModeAmbientString, page, page);

            var count = 0;
            while (count < maxMatches)
            {
                var hlts = Activator.CreateInstance(hltsType);
                var args = new object[] { 0, "", "", hlts };
                var code = runMethod.Invoke(search, args)?.ToString() ?? "";
                if (code.EndsWith("found", StringComparison.OrdinalIgnoreCase))
                {
                    if (combinedHlts == null) combinedHlts = Activator.CreateInstance(hltsType);
                    Cv.Call(combinedHlts, "Add", hlts);

                    Cv.Call(hlts, "Begin", doc);
                    while ((bool)Cv.Call(hlts, "HasNext"))
                    {
                        var quads = (double[])Cv.Call(hlts, "GetCurrentQuads");
                        if (quads != null && quads.Length >= 8)
                        {
                            for (var i = 0; i + 7 < quads.Length; i += 8)
                            {
                                var minX = Math.Min(Math.Min(quads[i], quads[i + 2]), Math.Min(quads[i + 4], quads[i + 6]));
                                var minY = Math.Min(Math.Min(quads[i + 1], quads[i + 3]), Math.Min(quads[i + 5], quads[i + 7]));
                                var maxX = Math.Max(Math.Max(quads[i], quads[i + 2]), Math.Max(quads[i + 4], quads[i + 6]));
                                var maxY = Math.Max(Math.Max(quads[i + 1], quads[i + 3]), Math.Max(quads[i + 5], quads[i + 7]));
                                matchedRects.Add(new[] { minX, minY, maxX, maxY });
                            }
                        }
                        Cv.Call(hlts, "Next");
                    }
                    count++;
                }
                else if (code.EndsWith("done", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
            }
            return count;
        }

        private static void BuildPdfSearchCandidates(
            string passageText,
            string[] queryTerms,
            out List<string> tier1Phrases,
            out List<string> tier2Terms,
            out List<string> tier3Openers)
        {
            tier1Phrases = new List<string>();
            tier2Terms = new List<string>();
            tier3Openers = new List<string>();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var norm = NormalizeWhitespace(passageText ?? "");
            var words = norm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (words.Length > 0 && queryTerms != null)
            {
                var matchWordIdx = -1;
                foreach (var term in queryTerms)
                {
                    if (string.IsNullOrEmpty(term)) continue;
                    for (var w = 0; w < words.Length; w++)
                    {
                        if (words[w].IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                            words[w].IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matchWordIdx = w;
                            break;
                        }
                    }
                    if (matchWordIdx >= 0) break;
                }

                if (matchWordIdx >= 0)
                {
                    AddWordWindow(tier1Phrases, seen, words, matchWordIdx, 2);
                    AddWordWindow(tier1Phrases, seen, words, matchWordIdx, 1);
                    var exactWord = words[matchWordIdx].Trim(',', '.', ';', ':', '(', ')', '"', '\'', '“', '”', '‘', '’');
                    if (exactWord.Length >= 2 && seen.Add(exactWord)) tier1Phrases.Add(exactWord);
                }
            }

            if (queryTerms != null)
            {
                foreach (var term in queryTerms)
                {
                    if (!string.IsNullOrWhiteSpace(term) && term.Length >= 2 && seen.Add(term))
                    {
                        tier2Terms.Add(term);
                    }
                }
            }

            if (words.Length >= 5)
            {
                var p5 = string.Join(" ", words.Take(5));
                if (seen.Add(p5)) tier3Openers.Add(p5);
            }
            if (words.Length >= 3)
            {
                var p3 = string.Join(" ", words.Take(3));
                if (seen.Add(p3)) tier3Openers.Add(p3);
            }
        }

        private static void AddWordWindow(List<string> target, HashSet<string> seen, string[] words, int centerIdx, int radius)
        {
            var start = Math.Max(0, centerIdx - radius);
            var end = Math.Min(words.Length - 1, centerIdx + radius);
            if (end <= start) return;
            var phrase = string.Join(" ", words.Skip(start).Take(end - start + 1));
            if (phrase.Length >= 3 && seen.Add(phrase))
            {
                target.Add(phrase);
            }
        }

        private static string NormalizeWhitespace(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts);
        }

        private object ResolvePdfLocation(object reference, string preferredLocationId)
        {
            object firstPdf = null;
            foreach (var loc in Attachments.ElectronicLocations(reference))
            {
                var locId = Cv.Get(loc, "Id")?.ToString();
                if (!string.IsNullOrEmpty(preferredLocationId) &&
                    string.Equals(locId, preferredLocationId, StringComparison.OrdinalIgnoreCase))
                {
                    return loc;
                }
                if (firstPdf == null)
                {
                    var info = Attachments.Describe(loc, reference);
                    if ((info.FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        firstPdf = loc;
                    }
                }
            }
            return firstPdf;
        }

        private object FindKnowledgeItemInReference(object reference, string chunkId)
        {
            if (reference == null || string.IsNullOrEmpty(chunkId)) return null;
            var parts = chunkId.Split(':');
            if (parts.Length < 3 || !string.Equals(parts[1], "ki", StringComparison.OrdinalIgnoreCase)) return null;
            Guid targetId;
            if (!Guid.TryParse(parts[2], out targetId)) return null;

            foreach (var ki in Cv.Items(Cv.Get(reference, "Quotations")))
            {
                if (Equals(Cv.Get(ki, "Id"), targetId)) return ki;
            }
            return null;
        }

        private bool HasLinkedPdfAnnotation(object knowledgeItem)
        {
            if (knowledgeItem == null || _mainForm == null || _mainForm.IsDisposed) return false;
            var project = Cv.Get(_mainForm, "Project");
            if (project == null) return false;
            foreach (var link in Cv.Items(Cv.Get(project, "EntityLinks")))
            {
                if (ReferenceEquals(Cv.Get(link, "Source"), knowledgeItem))
                {
                    var target = Cv.Get(link, "Target");
                    if (target != null && target.GetType().Name == "Annotation") return true;
                }
            }
            return false;
        }

        private static void ShowLocationPreview(Form mainForm, object location)
        {
            var pbType = Cv.FindType("SwissAcademic.Citavi.PreviewBehaviour");
            var skipVal = pbType != null ? Enum.Parse(pbType, "SkipEntryPage") : null;
            if (skipVal != null)
            {
                Cv.Call(mainForm, "ShowLocationPreview", location, skipVal);
            }
        }

        private static string ExtractLocationIdFromChunkId(string chunkId)
        {
            if (string.IsNullOrEmpty(chunkId)) return null;
            var parts = chunkId.Split(':');
            if (parts.Length >= 5 &&
                string.Equals(parts[1], "page", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(parts[2], "default", StringComparison.OrdinalIgnoreCase))
            {
                return parts[2];
            }
            return null;
        }

        private static object GetPropAny(object target, string name)
        {
            if (target == null) return null;
            var p = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return p != null ? p.GetValue(target, null) : null;
        }

        private static object GetFieldAny(object target, string name)
        {
            if (target == null) return null;
            var t = target.GetType();
            while (t != null)
            {
                var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(target);
                t = t.BaseType;
            }
            return null;
        }

        private static bool SetPropIfWritable(object target, string name, object value)
        {
            if (target == null) return false;
            var p = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite)
            {
                p.SetValue(target, value, null);
                return true;
            }
            return false;
        }

        private static void SetEnumProp(object target, string propName, string enumMemberName)
        {
            if (target == null) return;
            var p = target.GetType().GetProperty(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite && p.PropertyType.IsEnum)
            {
                var val = Enum.Parse(p.PropertyType, enumMemberName, true);
                p.SetValue(target, val, null);
            }
        }

        private static object InvokeAny(object target, string methodName, params object[] args)
        {
            if (target == null) return null;
            var methods = target.GetType()
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(m => m.Name == methodName && m.GetParameters().Length == args.Length)
                .ToArray();
            if (methods.Length == 1)
            {
                return methods[0].Invoke(target, args);
            }
            foreach (var m in methods)
            {
                var ps = m.GetParameters();
                var ok = true;
                for (var i = 0; i < ps.Length; i++)
                {
                    if (args[i] != null && !ps[i].ParameterType.IsInstanceOfType(args[i]))
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok) return m.Invoke(target, args);
            }
            return null;
        }

        private void CopySelectedPassage()
        {
            if (_selectedHit == null) return;
            var text = (_selectedFullText ?? _selectedHit.Text ?? "").Trim();
            if (text.Length == 0) return;

            var cite = !string.IsNullOrEmpty(_selectedShortCitation) ? _selectedShortCitation : _selectedHit.ShortCitation;
            var page = FormatPageShort(_selectedHit.PrintedPage, _selectedHit.PdfPage, _selectedHit.SourceType);
            var formatted = string.IsNullOrEmpty(page)
                ? "\"" + text + "\"\r\n— " + cite
                : "\"" + text + "\"\r\n— " + cite + ", " + page;

            Clipboard.SetText(formatted);
            _lblCoverage.Text = "Copied passage + citation to clipboard.";
        }

        private void AddSelectedAsKnowledgeItem()
        {
            if (BridgeConfig.Current != null && BridgeConfig.Current.ReadOnly)
            {
                MessageBox.Show(this, "Citavi MCP is in ReadOnly mode; creating Knowledge Items is disabled.",
                    "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_selectedHit == null || string.IsNullOrEmpty(_selectedHit.ReferenceId))
            {
                return;
            }

            var exactText = (_selectedFullText ?? _selectedHit.Text ?? "").Trim();
            if (exactText.Length == 0)
            {
                MessageBox.Show(this, "Selected passage has no text.", "Citavi MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_selectedHit.SecondaryClaim)
            {
                var confirm = MessageBox.Show(
                    this,
                    "This chunk is flagged as a secondary/cited claim (secondaryClaim = true). Verify the primary source before citing.\n\nAdd as DirectQuotation anyway?",
                    "Secondary Claim Warning",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (confirm != DialogResult.Yes)
                {
                    return;
                }
            }

            try
            {
                var reference = FindReferenceById(_selectedHit.ReferenceId);
                if (reference == null)
                {
                    MessageBox.Show(this, "Reference not found in the active Citavi project.", "Citavi MCP",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var quotationTypeEnum = Cv.RequireType("SwissAcademic.Citavi.QuotationType");
                var quotationType = Enum.Parse(quotationTypeEnum, "DirectQuotation", true);
                var kiType = Cv.RequireType("SwissAcademic.Citavi.KnowledgeItem");

                var ki = Cv.CreateFirst(kiType, new[] { reference, quotationType }, new[] { reference });
                if (Cv.Has(ki, "QuotationType") && !Equals(Cv.Get(ki, "QuotationType"), quotationType))
                {
                    var qp = kiType.GetProperty("QuotationType");
                    if (qp != null && qp.CanWrite)
                    {
                        qp.SetValue(ki, quotationType, null);
                    }
                }

                ki = Cv.AddTo(Cv.Get(reference, "Quotations"), ki);
                Cv.SetFromString(ki, "Text", exactText);

                var pageRange = !string.IsNullOrEmpty(_selectedHit.PrintedPage)
                    ? _selectedHit.PrintedPage
                    : (_selectedHit.PdfPage > 0 ? "PDF p." + _selectedHit.PdfPage : "");
                if (!string.IsNullOrWhiteSpace(pageRange))
                {
                    Cv.SetFromString(ki, "PageRange", pageRange);
                }

                var coreStatement = BuildCoreStatement(exactText);
                if (!string.IsNullOrWhiteSpace(coreStatement))
                {
                    Cv.SetFromString(ki, "CoreStatement", coreStatement);
                }

                _lblCoverage.Text = "Added DirectQuotation Knowledge Item to " + _selectedHit.ShortCitation + ".";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to create Knowledge Item: " + ex.Message, "Citavi MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private object FindReferenceById(string referenceId)
        {
            if (_mainForm == null || _mainForm.IsDisposed) return null;
            var project = Cv.Get(_mainForm, "Project");
            if (project == null) return null;

            Guid targetGuid;
            if (!Guid.TryParse(referenceId, out targetGuid)) return null;

            foreach (var r in Cv.Items(Cv.Get(project, "References")))
            {
                if (Equals(Cv.Get(r, "Id"), targetGuid))
                {
                    return r;
                }
            }
            return null;
        }

        private void ClearSelectionAndPreview()
        {
            _selectedHit = null;
            _selectedFullText = null;
            _selectedShortCitation = null;
            UpdateActionButtons();
        }

        private void UpdateActionButtons()
        {
            var hasHit = _selectedHit != null && !string.IsNullOrEmpty(_selectedHit.ReferenceId);
            _btnGoToRef.Enabled = hasHit;
            _btnCopyPassage.Enabled = hasHit;
            var readOnly = BridgeConfig.Current != null && BridgeConfig.Current.ReadOnly;
            _btnCreateKi.Enabled = hasHit && !readOnly;
        }

        private void SetBusyState(bool busy, string statusText)
        {
            _btnSearch.Enabled = !busy;
            UseWaitCursor = busy;
            if (statusText != null)
            {
                _lblCoverage.Text = statusText;
            }
        }

        private void MarshalToUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (!IsDisposed) action();
                }));
            }
            catch
            {
                // Ignore if form closed during async callback.
            }
        }

        private static List<string> ExtractContextTexts(JArray arr)
        {
            var list = new List<string>();
            if (arr == null) return list;
            foreach (var item in arr.OfType<JObject>())
            {
                var t = (string)item["text"];
                if (!string.IsNullOrWhiteSpace(t))
                {
                    list.Add(t.Trim());
                }
            }
            return list;
        }

        private static string FormatCoverage(JObject result, int shownCount)
        {
            if (result == null) return shownCount + " hit(s).";
            var totalCandidates = (int?)result["totalCandidates"] ?? shownCount;
            var cov = result["coverage"] as JObject;
            if (cov == null) return shownCount + " hit(s) (candidates: " + totalCandidates + ").";

            var inScope = (int?)cov["referencesInScope"] ?? 0;
            var indexed = (int?)cov["referencesIndexed"] ?? 0;
            var missing = (int?)cov["referencesMissingText"] ?? 0;
            var stale = (int?)cov["referencesStale"] ?? 0;
            var byMeaning = (bool?)(result["semantic"] as JObject)?["used"] ?? false;
            return string.Format(
                T("{0} hit(s) ({1} candidates, {6})  |  Coverage: {2}/{3} refs indexed, {4} missing text, {5} stale",
                    "{0} sonuç ({1} aday, {6})  |  Dizindeki eser: {2}/{3}, metni olmayan: {4}, eskimiş: {5}"),
                shownCount, totalCandidates, indexed, inScope, missing, stale,
                byMeaning ? T("by meaning", "anlama göre") : T("by words", "kelimeye göre"));
        }

        private static string FormatPageShort(string printedPage, int pdfPage, string sourceType)
        {
            switch ((sourceType ?? "").ToLowerInvariant())
            {
                case "abstract":
                    return "abs";
                case "note":
                    return "note";
                case "knowledge":
                    return !string.IsNullOrWhiteSpace(printedPage) ? "p." + printedPage : "KI";
                default:
                    if (!string.IsNullOrWhiteSpace(printedPage))
                    {
                        var pdfStr = pdfPage.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        return (pdfPage > 0 && printedPage != pdfStr)
                            ? "p." + printedPage + " (" + pdfPage + ")"
                            : "p." + printedPage;
                    }
                    return pdfPage > 0 ? "pdf " + pdfPage : "";
            }
        }

        private static string FormatPageLong(string printedPage, int pdfPage, string sourceType)
        {
            switch ((sourceType ?? "").ToLowerInvariant())
            {
                case "abstract":
                    return "Abstract";
                case "note":
                    return "Reference note";
                case "knowledge":
                    return !string.IsNullOrWhiteSpace(printedPage)
                        ? "Knowledge Item (p. " + printedPage + ")"
                        : "Knowledge Item";
                default:
                    if (!string.IsNullOrWhiteSpace(printedPage))
                    {
                        var pdfStr = pdfPage.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (pdfPage > 0 && printedPage != pdfStr)
                        {
                            return "p. " + printedPage + " (PDF p. " + pdfPage + ")";
                        }
                        return "p. " + printedPage;
                    }
                    return pdfPage > 0 ? "PDF p. " + pdfPage : "";
            }
        }

        private static string NormalizeSnippet(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var singleLine = text.Replace("\r", " ").Replace("\n", " ").Trim();
            while (singleLine.Contains("  "))
            {
                singleLine = singleLine.Replace("  ", " ");
            }
            return singleLine.Length > 160 ? singleLine.Substring(0, 157) + "..." : singleLine;
        }

        private static string BuildCoreStatement(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return cleaned.Length > 90 ? cleaned.Substring(0, 87) + "..." : cleaned;
        }

        private static string[] ExtractQueryTerms(string[] queries)
        {
            var terms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in queries)
            {
                if (string.IsNullOrWhiteSpace(q)) continue;
                var parts = q.Split(new[] { ' ', '\t', ',', '.', ':', ';', '"', '\'', '(', ')' },
                    StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    if (p.Length >= 2)
                    {
                        terms.Add(p);
                    }
                }
            }
            return terms.OrderByDescending(t => t.Length).ToArray();
        }
    }
}
