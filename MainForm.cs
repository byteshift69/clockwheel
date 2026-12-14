using System.Text.Json;

namespace ClockwheelGen;

public sealed class MainForm : Form
{
    private const string AppTitle = "BYTESHiFT's Clockwheel Generator";
    private static readonly string[] PlaylistExts = { ".m3u", ".m3u8" };

    private readonly Dictionary<string, List<Track>> _playlists = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase); // pool name -> file path
    private readonly ListBox _poolList = new() { Dock = DockStyle.Fill, AllowDrop = true };
    private readonly SlotListBox _templateList = new() { Dock = DockStyle.Fill, SelectionMode = SelectionMode.MultiExtended };
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
    private readonly NumericUpDown _sep = new() { Minimum = 0, Maximum = 10000, Value = 60, Width = 70 };
    private readonly NumericUpDown _total = new() { Minimum = 1, Maximum = 100000, Value = 100, Width = 70 };
    private readonly CheckBox _finishTemplate = new() { Text = "Finish on template boundary", AutoSize = true, Checked = true, Margin = new Padding(8, 5, 3, 0) };
    private readonly ComboBox _outEnc = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly Button _save = new() { Text = "Save M3U...", AutoSize = true, Enabled = false };
    private List<Track>? _lastResult;
    private string? _sessionPath;

    // Template drag-to-reorder state
    private const string SlotFormat = "ClockwheelGen.TemplateSlotIndex";
    private int[] _dragSet = Array.Empty<int>();   // slots that will be dragged together
    private int _dragIndex = -1;        // slot under the mouse when the button went down
    private Point _dragStart;
    private const string PoolFormat = "ClockwheelGen.PoolName";
    private int _poolDragIndex = -1;    // input-list entry under the mouse when the button went down
    private Point _poolDragStart;
    private int _dropIndex = -1;        // insertion position (0..Count) while dragging, -1 = none

    public MainForm()
    {
        Text = AppTitle;
        Size = new Size(900, 660);

        _mode.Items.AddRange(new object[] { "Minutes", "Songs" });
        _mode.SelectedIndex = 0;
        _outEnc.Items.AddRange(new object[] { "UTF-8", "UTF-8 with BOM", "Windows-1252 (ANSI)" });
        _outEnc.SelectedIndex = 0;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        root.Controls.Add(Group("Input playlists (drop files here; double-click or drag to template)", _poolList,
            Btn("Add M3U...", AddPlaylistDialog), Btn("Remove", RemovePlaylist)), 0, 0);
        root.Controls.Add(Group("Clock template (Drag or use up/down buttons to reorder)", _templateList,
            Btn("Add slot", AddSlot), Btn("Remove", RemoveSlot), Btn("Up", () => Move(-1)), Btn("Down", () => Move(1))), 1, 0);

        var settings = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        settings.Controls.Add(new Label { Text = "Artist separation:", AutoSize = true, Margin = new Padding(3, 8, 3, 0) });
        settings.Controls.Add(_sep);
        settings.Controls.Add(_mode);
        settings.Controls.Add(new Label { Text = "Minimum songs to generate:", AutoSize = true, Margin = new Padding(15, 8, 3, 0) });
        settings.Controls.Add(_total);
        settings.Controls.Add(_finishTemplate);
        settings.Controls.Add(new Label { Text = "Output encoding:", AutoSize = true, Margin = new Padding(15, 8, 3, 0) });
        settings.Controls.Add(_outEnc);
        settings.Controls.Add(Btn("Generate", Generate));
        settings.Controls.Add(_save);
        _save.Click += (_, _) => SaveM3u();
        root.Controls.Add(settings, 0, 1);
        root.SetColumnSpan(settings, 2);

        root.Controls.Add(_log, 0, 2);
        root.SetColumnSpan(_log, 2);
        Controls.Add(root);

        // Menu (added after the root panel so it docks above it)
        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("&New session", null, (_, _) => NewSession()) { ShortcutKeys = Keys.Control | Keys.N });
        file.DropDownItems.Add(new ToolStripMenuItem("&Open session...", null, (_, _) => OpenSession()) { ShortcutKeys = Keys.Control | Keys.O });
        file.DropDownItems.Add(new ToolStripMenuItem("&Save session", null, (_, _) => SaveSession(false)) { ShortcutKeys = Keys.Control | Keys.S });
        file.DropDownItems.Add(new ToolStripMenuItem("Save session &as...", null, (_, _) => SaveSession(true)) { ShortcutKeys = Keys.Control | Keys.Shift | Keys.S });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));
        menu.Items.Add(file);
        Controls.Add(menu);
        MainMenuStrip = menu;

        // Drag & drop of playlist files onto the input list
        _poolList.DragEnter += OnDragEnter;
        _poolList.DragDrop += OnDragDrop;

        // Drag slots within the template to reorder them
        SetupTemplateDragDrop();
        // Drag input-list entries into the template at a chosen position
        SetupPoolDrag();

        // Double-click an input entry to append it to the template
        _poolList.MouseDoubleClick += (_, e) =>
        {
            var i = _poolList.IndexFromPoint(e.Location);
            if (i >= 0) _templateList.Items.Add(_poolList.Items[i]);
        };
    }

    // ---------- Template drag-to-reorder ----------

    private void SetupTemplateDragDrop()
    {
        _templateList.AllowDrop = true;
        _templateList.DrawMode = DrawMode.OwnerDrawFixed;   // lets us draw the insertion line
        _templateList.DrawItem += DrawTemplateItem;

        _templateList.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _dragIndex = _templateList.IndexFromPoint(e.Location);
            _dragStart = e.Location;
            if (_dragIndex < 0) return;

            // The list leaves a multi-selection intact when you press on one of its selected slots
            _dragSet = _templateList.SelectedIndices.Cast<int>().ToArray();
            if (!_dragSet.Contains(_dragIndex)) _dragIndex = -1;   // e.g. Ctrl-click that deselected it
        };
        _templateList.MouseUp += (_, _) => _dragIndex = -1;
        _templateList.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _dragIndex < 0) return;
            var d = SystemInformation.DragSize;
            if (Math.Abs(e.X - _dragStart.X) < d.Width / 2 && Math.Abs(e.Y - _dragStart.Y) < d.Height / 2) return;
            var set = _dragSet;
            _dragIndex = -1;

            _templateList.CancelPendingClick();   // we're dragging, so the click must not collapse the selection

            _templateList.DoDragDrop(new DataObject(SlotFormat, set), DragDropEffects.Move);
        };

        _templateList.DragEnter += TemplateDragOver;
        _templateList.DragOver += TemplateDragOver;
        _templateList.DragLeave += (_, _) => { _dropIndex = -1; _templateList.Invalidate(); };
        _templateList.DragDrop += (_, e) =>
        {
            var to = _dropIndex;
            _dropIndex = -1;
            if (to >= 0 && e.Data?.GetData(PoolFormat) is string poolName)
            {
                // Dragged in from the input list: insert a new slot at the drop position
                var at = Math.Min(to, _templateList.Items.Count);
                _templateList.Items.Insert(at, poolName);
                _templateList.SelectedIndex = at;
            }
            else if (to >= 0 && e.Data?.GetData(SlotFormat) is int[] moved && moved.Length > 0)
            {
                var idxs = moved.Where(i => i >= 0 && i < _templateList.Items.Count).Distinct().OrderBy(i => i).ToList();
                if (idxs.Count > 0)
                {
                    var target = to - idxs.Count(i => i < to);   // account for the removed items
                    var contiguous = idxs[^1] - idxs[0] == idxs.Count - 1;
                    if (!(contiguous && target == idxs[0]))      // otherwise nothing would change
                    {
                        var items = idxs.Select(i => _templateList.Items[i]).ToList();
                        foreach (var i in Enumerable.Reverse(idxs)) _templateList.Items.RemoveAt(i);
                        for (var k = 0; k < items.Count; k++) _templateList.Items.Insert(target + k, items[k]);
                    }
                    _templateList.ClearSelected();
                    for (var k = 0; k < idxs.Count; k++) _templateList.SetSelected(target + k, true);
                }
            }
            _templateList.Invalidate();
        };
    }

    private void SetupPoolDrag()
    {
        _poolList.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _poolDragIndex = _poolList.IndexFromPoint(e.Location);
            _poolDragStart = e.Location;
        };
        _poolList.MouseUp += (_, _) => _poolDragIndex = -1;
        _poolList.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _poolDragIndex < 0) return;
            var d = SystemInformation.DragSize;
            if (Math.Abs(e.X - _poolDragStart.X) < d.Width / 2 && Math.Abs(e.Y - _poolDragStart.Y) < d.Height / 2) return;
            var idx = _poolDragIndex;
            _poolDragIndex = -1;
            if (idx < _poolList.Items.Count && _poolList.Items[idx] is string name)
                _poolList.DoDragDrop(new DataObject(PoolFormat, name), DragDropEffects.Copy);
        };
    }

    private void TemplateDragOver(object? sender, DragEventArgs e)
    {
        var isSlot = e.Data?.GetDataPresent(SlotFormat) == true;
        var isPool = e.Data?.GetDataPresent(PoolFormat) == true;
        if (!isSlot && !isPool) { e.Effect = DragDropEffects.None; return; }
        e.Effect = isPool ? DragDropEffects.Copy : DragDropEffects.Move;

        var pt = _templateList.PointToClient(new Point(e.X, e.Y));
        var i = _templateList.IndexFromPoint(pt);
        int pos;
        if (i < 0) pos = _templateList.Items.Count;
        else
        {
            var r = _templateList.GetItemRectangle(i);
            pos = pt.Y > r.Top + r.Height / 2 ? i + 1 : i;   // upper half = before, lower half = after
        }
        if (pos != _dropIndex) { _dropIndex = pos; _templateList.Invalidate(); }
    }

    private void DrawTemplateItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index >= 0)
            TextRenderer.DrawText(e.Graphics, _templateList.Items[e.Index].ToString(), e.Font ?? _templateList.Font,
                e.Bounds, e.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        // Insertion marker: above the target item, or below the last item when dropping at the end
        if (_dropIndex >= 0)
        {
            using var pen = new Pen(SystemColors.HotTrack, 2);
            if (e.Index == _dropIndex)
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Top + 1, e.Bounds.Right, e.Bounds.Top + 1);
            else if (_dropIndex == _templateList.Items.Count && e.Index == _dropIndex - 1)
                e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }
        e.DrawFocusRectangle();
    }

    // ---------- UI helpers ----------

    private static Button Btn(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => click();
        return b;
    }

    private static GroupBox Group(string title, ListBox list, params Button[] buttons)
    {
        var g = new GroupBox { Text = title, Dock = DockStyle.Fill };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        bar.Controls.AddRange(buttons);
        g.Controls.Add(list);
        g.Controls.Add(bar);
        return g;
    }

    private void Log(string s) => _log.AppendText(s + Environment.NewLine);

    private void UpdateTitle() =>
        Text = _sessionPath == null ? AppTitle : $"{AppTitle} - {Path.GetFileName(_sessionPath)}";

    // ---------- Playlists ----------

    private void AddPlaylistDialog()
    {
        using var dlg = new OpenFileDialog { Filter = "Playlists (*.m3u;*.m3u8)|*.m3u;*.m3u8", Multiselect = true };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        foreach (var f in dlg.FileNames) LoadPlaylist(f);
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files)
        {
            if (PlaylistExts.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) LoadPlaylist(f);
            else Log($"Ignored dropped file (not .m3u/.m3u8): {f}");
        }
    }

    // Loads a playlist into the pool list. Returns true on success.
    private bool LoadPlaylist(string file, string? nameOverride = null)
    {
        try
        {
            var full = Path.GetFullPath(file);
            if (_paths.Values.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                Log($"Already loaded: {full}");
                return false;
            }
            var baseName = nameOverride ?? Path.GetFileNameWithoutExtension(full);
            var name = baseName;
            for (var n = 2; _playlists.ContainsKey(name); n++) name = $"{baseName} ({n})";

            var tracks = M3uParser.Load(full);
            _playlists[name] = tracks;
            _paths[name] = full;
            _poolList.Items.Add(name);
            Log($"Loaded '{name}': {tracks.Count} tracks, {tracks.Count(t => t.ArtistKey.Length == 0)} without artist info.");
            return true;
        }
        catch (Exception ex)
        {
            Log($"Failed to load {file}: {ex.Message}");
            return false;
        }
    }

    private void RemovePlaylist()
    {
        if (_poolList.SelectedItem is not string name) return;
        _playlists.Remove(name);
        _paths.Remove(name);
        _poolList.Items.Remove(name);
    }

    // ---------- Template ----------

    private void AddSlot()
    {
        if (_poolList.SelectedItem is string name) _templateList.Items.Add(name);
    }

    private void RemoveSlot()
    {
        foreach (var i in _templateList.SelectedIndices.Cast<int>().OrderByDescending(i => i).ToList())
            _templateList.Items.RemoveAt(i);
    }

    private void Move(int delta)
    {
        var sel = _templateList.SelectedIndices.Cast<int>().OrderBy(i => i).ToList();
        if (sel.Count == 0) return;
        if (delta < 0 ? sel[0] == 0 : sel[^1] == _templateList.Items.Count - 1) return;   // already at the edge
        if (delta > 0) sel.Reverse();   // move the lowest items first when going down
        foreach (var i in sel)
        {
            var item = _templateList.Items[i];
            _templateList.Items.RemoveAt(i);
            _templateList.Items.Insert(i + delta, item);
        }
        _templateList.ClearSelected();
        foreach (var i in sel) _templateList.SetSelected(i + delta, true);
    }

    // ---------- Generate / save M3U ----------

    private void Generate()
    {
        var template = _templateList.Items.Cast<string>().ToList();
        var opt = new GeneratorOptions
        {
            Mode = _mode.SelectedIndex == 0 ? SeparationMode.Minutes : SeparationMode.Songs,
            Separation = (double)_sep.Value,
            TotalSongs = (int)_total.Value,
            FinishTemplate = _finishTemplate.Checked
        };
        var res = ClockwheelGenerator.Generate(_playlists, template, opt);
        _lastResult = res.Tracks;
        foreach (var w in res.Warnings) Log("WARNING: " + w);
        Log($"Generated {res.Tracks.Count} tracks, running time {FormatDuration(res.Duration)} " +
            $"(minimum was {opt.TotalSongs}) with {res.Warnings.Count} warnings.");
        if (res.EstimatedDurations > 0)
            Log($"Note: {res.EstimatedDurations} tracks had no duration info and were estimated at " +
                $"{opt.DefaultDuration.TotalMinutes:0.#} min each.");
        _save.Enabled = res.Tracks.Count > 0;
    }

    private static string FormatDuration(TimeSpan d) => $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}";

    private void SaveM3u()
    {
        if (_lastResult == null) return;
        using var dlg = new SaveFileDialog { Filter = "M3U playlist (*.m3u;*.m3u8)|*.m3u;*.m3u8", FileName = "master.m3u" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        System.Text.Encoding enc = _outEnc.SelectedIndex switch
        {
            1 => new System.Text.UTF8Encoding(true),
            2 => System.Text.Encoding.GetEncoding(1252, System.Text.EncoderFallback.ExceptionFallback,
                                                  System.Text.DecoderFallback.ReplacementFallback),
            _ => new System.Text.UTF8Encoding(false)
        };
        try
        {
            M3uWriter.Save(dlg.FileName, _lastResult, enc);
            Log($"Saved {dlg.FileName} ({_outEnc.SelectedItem})");
        }
        catch (System.Text.EncoderFallbackException ex)
        {
            Log($"Can't save as Windows-1252: a character isn't representable ({ex.Message}). Choose a UTF-8 option.");
        }
    }

    // ---------- Sessions ----------

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private void ClearAll()
    {
        _playlists.Clear();
        _paths.Clear();
        _poolList.Items.Clear();
        _templateList.Items.Clear();
        _lastResult = null;
        _save.Enabled = false;
    }

    private void NewSession()
    {
        ClearAll();
        _sessionPath = null;
        UpdateTitle();
        Log("New session.");
    }

    private SessionFile BuildSession() => new()
    {
        Playlists = _poolList.Items.Cast<string>().Select(n => new PlaylistRef(n, _paths[n])).ToList(),
        Template = _templateList.Items.Cast<string>().ToList(),
        Mode = _mode.SelectedItem?.ToString() ?? "Minutes",
        Separation = _sep.Value,
        TotalSongs = (int)_total.Value,
        FinishOnTemplateBoundary = _finishTemplate.Checked,
        OutputEncoding = _outEnc.SelectedItem?.ToString() ?? "UTF-8"
    };

    private void SaveSession(bool saveAs)
    {
        var path = _sessionPath;
        if (saveAs || path == null)
        {
            using var dlg = new SaveFileDialog
            {
                Filter = "Clockwheel session (*.cwsession)|*.cwsession",
                DefaultExt = "cwsession",
                FileName = path == null ? "session.cwsession" : Path.GetFileName(path)
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;
            path = dlg.FileName;
        }
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(BuildSession(), JsonOpts));
            _sessionPath = path;
            UpdateTitle();
            Log($"Session saved: {path}");
        }
        catch (Exception ex) { Log($"Failed to save session: {ex.Message}"); }
    }

    private void OpenSession()
    {
        using var dlg = new OpenFileDialog { Filter = "Clockwheel session (*.cwsession)|*.cwsession|All files (*.*)|*.*" };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        SessionFile? s;
        try { s = JsonSerializer.Deserialize<SessionFile>(File.ReadAllText(dlg.FileName)); }
        catch (Exception ex) { Log($"Failed to read session: {ex.Message}"); return; }
        if (s == null) { Log("Session file is empty."); return; }

        ClearAll();
        var sessionDir = Path.GetDirectoryName(Path.GetFullPath(dlg.FileName)) ?? "";

        foreach (var p in s.Playlists)
        {
            var file = p.Path;
            if (!File.Exists(file))
            {
                // Fallback: same filename next to the session file (handy if the folder was moved)
                var alt = Path.Combine(sessionDir, Path.GetFileName(file));
                if (File.Exists(alt)) file = alt;
                else { Log($"WARNING: playlist file not found: {p.Path}"); continue; }
            }
            LoadPlaylist(file, p.Name);
        }

        foreach (var slot in s.Template)
        {
            _templateList.Items.Add(slot);
            if (!_playlists.ContainsKey(slot)) Log($"WARNING: template slot '{slot}' refers to a playlist that isn't loaded.");
        }

        SetCombo(_mode, s.Mode);
        SetCombo(_outEnc, s.OutputEncoding);
        _sep.Value = Math.Clamp(s.Separation, _sep.Minimum, _sep.Maximum);
        _total.Value = Math.Clamp(s.TotalSongs, (int)_total.Minimum, (int)_total.Maximum);
        _finishTemplate.Checked = s.FinishOnTemplateBoundary;

        _sessionPath = dlg.FileName;
        UpdateTitle();
        Log($"Session loaded: {dlg.FileName}");
    }

    private static void SetCombo(ComboBox box, string text)
    {
        var i = box.Items.IndexOf(text);
        box.SelectedIndex = i >= 0 ? i : 0;
    }
}

// A ListBox for dragging several selected items at once. Normally, pressing the mouse on one item of a
// multi-selection immediately collapses the selection to that item, so the other items appear
// deselected before the drag can begin. This control swallows that press instead: the selection stays
// visible, and it only collapses to the clicked item if the button is released without a drag.
internal sealed class SlotListBox : ListBox
{
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;

    private int _pendingCollapse = -1;   // item to select alone if the press turns out to be a plain click

    // Called by the form when a drag starts, so releasing the button won't collapse the selection.
    public void CancelPendingClick()
    {
        _pendingCollapse = -1;
        Capture = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_LBUTTONDOWN)
        {
            var lp = m.LParam.ToInt64();
            var x = unchecked((short)(lp & 0xFFFF));
            var y = unchecked((short)((lp >> 16) & 0xFFFF));
            var hit = IndexFromPoint(x, y);
            var plain = (ModifierKeys & (Keys.Control | Keys.Shift)) == 0;

            if (plain && hit >= 0 && SelectedIndices.Count > 1 && GetSelected(hit))
            {
                if (!Focused) Focus();
                _pendingCollapse = hit;
                Capture = true;   // keep receiving MouseMove/MouseUp for this press
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                return;           // don't let the native control collapse the selection
            }
        }

        base.WndProc(ref m);

        if (m.Msg == WM_LBUTTONUP && _pendingCollapse >= 0)
        {
            var hit = _pendingCollapse;
            _pendingCollapse = -1;
            Capture = false;
            if (hit < Items.Count)
            {
                BeginUpdate();
                ClearSelected();
                SetSelected(hit, true);
                EndUpdate();
            }
        }
    }
}
