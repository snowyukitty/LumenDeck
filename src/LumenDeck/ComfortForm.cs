namespace LumenDeck;

internal class ComfortForm : Form
{
    private readonly ComfortSession _session;
    private readonly Func<ComfortProfile, Task<bool>> _remember, _applied;
    private ComfortProfile _saved;
    private readonly Label _current = new() { AutoSize = true };
    private readonly Label _remembered = new() { AutoSize = true };
    private readonly Label _notice = new() { AutoSize = true };
    private readonly Label _status = new() { AutoSize = true };
    private readonly ComboBox _modes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly FlatButton _applyMode = new("Apply mode") { AutoSize = true };
    private readonly FlatButton _save = new("Remember as comfortable") { AutoSize = true, Primary = true };
    private readonly FlatButton _restore = new("Restore remembered") { AutoSize = true };
    private readonly FlatButton _previous = new("Restore previous") { AutoSize = true };
    private readonly FlatButton _read = new("Read current") { AutoSize = true };
    private readonly FlatButton _close = new("Close") { AutoSize = true };
    public bool IsBusy { get; private set; }

    public ComfortForm(string name, ComfortSession session, ComfortProfile saved,
        Func<ComfortProfile, Task<bool>> remember, Func<ComfortProfile, Task<bool>> applied)
    {
        _session = session; _saved = saved; _remember = remember; _applied = applied;
        Text = "LumenDeck — Comfort settings";
        Font = Theme.Body; AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(540, 540); Size = new Size(680, 650);
        ShowInTaskbar = false; MinimizeBox = false;
        Theme.Colors(this, back: () => Theme.Base, fore: () => Theme.Ink);
        var content = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(22) };
        var title = new Label { Text = name, AutoSize = true, Font = Theme.Body };
        var intro = new Label { AutoSize = true,
            Text = "Keep the settings you actually like. Try one change, compare, then remember it.\nPrevious is available while this window stays open." };
        var modeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        modeRow.Controls.AddRange([new Label { Text = "LG picture mode", AutoSize = true, Padding = new Padding(0, 6, 8, 0) }, _modes, _applyMode]);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        actions.Controls.AddRange([_save, _restore, _previous, _read, _close]);
        content.Controls.AddRange([title, intro, _current, _remembered, modeRow, _notice]);
        foreach (Control control in content.Controls) control.Margin = new Padding(0, 0, 0, 16);
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(16, 8, 16, 12) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.Dock = DockStyle.Fill;
        _status.Margin = new Padding(3, 0, 3, 10);
        footer.Controls.Add(_status); footer.Controls.Add(actions);
        Controls.Add(content); Controls.Add(footer);
        content.SizeChanged += (_, _) =>
        {
            int width = Math.Max(220, content.ClientSize.Width - content.Padding.Horizontal - 24);
            foreach (var label in new[] { intro, _current, _remembered, _notice, _status }) label.MaximumSize = new Size(width, 0);
            actions.MaximumSize = modeRow.MaximumSize = new Size(width, 0);
        };
        _modes.AccessibleName = "LG hardware picture mode for " + name;
        _applyMode.Click += async (_, _) =>
        {
            string mode = _modes.SelectedItem as string;
            await Run(() => Change(() => _session.ApplyMode(mode)));
        };
        _read.Click += async (_, _) => await ReadCurrent();
        _save.Click += async (_, _) => await Run(async () =>
        {
            var reading = await Task.Run(_session.Refresh);
            if (!reading.CanRemember) throw new InvalidOperationException(reading.Notice);
            var wanted = reading.Profile with { RememberedAt = DateTimeOffset.Now };
            if (await _remember(wanted)) { _saved = wanted; _status.Text = "Comfort settings remembered. Your screen was not adjusted."; }
            else _status.Text = "Save was not confirmed. The previous remembered settings remain available.";
        });
        _restore.Click += async (_, _) => await Run(() => Change(() => _session.Restore(_saved)));
        _previous.Click += async (_, _) => await Run(() => Change(() => _session.Restore(_session.Previous)));
        _close.Click += (_, _) => Close();
        Shown += async (_, _) => await ReadCurrent();
        UpdateView();
    }
    private Task ReadCurrent() => Run(async () =>
    {
        await Task.Run(_session.Refresh);
        _status.Text = "Current settings read. Comfort is your judgment; no settings changed.";
    });
    private async Task Change(Func<ComfortReading> operation)
    {
        var reading = await Task.Run(operation);
        bool saved = await _applied(reading.Profile);
        _status.Text = saved ? "Applied and read back. Compare the same content before remembering this setting."
            : "Applied and read back, but saving was not confirmed. Keep this window open and retry after resolving the save warning.";
    }
    private async Task Run(Func<Task> operation)
    {
        if (IsBusy) return;
        IsBusy = true; _status.Text = "Reading or applying settings… LG mode requests can take a little while."; UpdateView();
        try { await operation(); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or TimeoutException or
            IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { _status.Text = ex.Message; }
        finally { IsBusy = false; if (!IsDisposed) UpdateView(); }
    }
    private void UpdateView()
    {
        var reading = _session.Current;
        _current.Text = "Current\n" + (reading?.Profile.Summary ?? "Read current settings to verify this display.");
        _remembered.Text = "Remembered\n" + (_saved?.Summary ?? "Nothing remembered yet.");
        _notice.Text = reading?.Notice ?? "Changes made elsewhere are discovered when you read again.";
        string selected = _modes.SelectedItem as string;
        _modes.Items.Clear();
        if (reading != null) _modes.Items.AddRange(reading.Modes);
        _modes.SelectedItem = reading?.Profile.HardwareMode ?? selected;
        _modes.Parent.Visible = reading?.Modes.Length > 0;
        _modes.Enabled = _applyMode.Enabled = !IsBusy && reading?.Modes.Length > 0;
        _save.Enabled = !IsBusy && reading?.CanRemember == true;
        _restore.Enabled = !IsBusy && _saved?.IsValid == true;
        _previous.Enabled = !IsBusy && _session.Previous != null;
        _read.Enabled = _close.Enabled = !IsBusy;
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowChrome.Apply(this); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (IsBusy) { e.Cancel = true; _status.Text = "Wait for the current operation to finish before closing."; }
        base.OnFormClosing(e);
        if (IsBusy) e.Cancel = true;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
