using System.Media;
using System.Runtime.InteropServices;
using System.Text.Json;

sealed class MainForm : Form
{
    sealed record Supply(int Address, Label Current, NumericUpDown Input, CheckBox Lock)
    {
        public int LockedValue;
    }

    static readonly string[] Nations = ["Spain", "England", "France", "Holland"];

    static readonly string[] RankNames =
        ["No rank", "Letter of Marque", "Captain", "Major", "Colonel", "Admiral", "Baron", "Count", "Marquis", "Duke"];

    static readonly string[] DifficultyNames = ["Apprentice", "Journeyman", "Adventurer", "Rogue", "Swashbuckler"];

    static readonly string[] SpecialityNames = ["Fencing", "Gunnery", "Navigation", "Medicine", "Wit and Charm"];

    static readonly string[] RelationNames = ["Peace treaty", "Neutral", "War"]; // -1, 0, 1 in the game

    // In the order of the bits in the game.
    static readonly string[] SpecialistNames =
        ["Carpenter", "Sailmaker", "Cooper", "Gunner", "Surgeon", "Navigator", "Quartermaster", "Cook"];

    // The upgraded version of each item, in the order of the game.
    static readonly string[] ItemNames =
    [
        "Perfectly Balanced Swords", "Brace of Pistols", "Metal Cuirass", "Silk Fencing Shirt", "Fine Telescope",
        "Spanish Rutter", "Precision Barometer", "Concertina", "Theatrical Disguise", "Incan Mystic Salve",
        "Carved Shaman Stick", "Sacred Relic", "Diamond Necklace", "Dancing Slippers", "Ostrich Feather Hat",
        "Skeleton Key", "Signal Flare"
    ];

    static readonly string[] ShipTypes =
    [
        "War Canoe", "Sloop", "Brigantine", "Coastal Barque", "Fluyt", "Merchantman", "Frigate", "Fast Galleon",
        "Trade Galleon", "Pinnace", "Sloop of War", "Brig", "Barque", "Large Fluyt", "Large Merchantman",
        "Large Frigate", "War Galleon", "Royal Galleon", "Mail Runner", "Royal Sloop", "Brig of War", "Ocean Barque",
        "West Indiaman", "East Indiaman", "Ship of the Line", "Flag Galleon", "Treasure Galleon"
    ];

    static readonly string[] Towns =
    [
        "Antigua", "Barbados", "Campeche", "Caracas", "Cartagena", "Coro", "Cumana", "Curacao", "Eleuthera",
        "Florida Keys", "Gibraltar", "Gran Granada", "Grand Bahama", "Guadeloupe", "Havana", "Leogane", "Maracaibo",
        "Margarita", "Martinique", "Montserrat", "Nevis", "Nassau", "Nombre de Dios", "Panama", "Petit-Goave",
        "Port-de-Paix", "Port Royale", "Puerto Bello", "Puerto Cabello", "Puerto Principe", "Rio de la Hacha",
        "San Juan", "Santa Catalina", "Santo Domingo", "Santiago", "Santa Marta", "St. Augustine", "St. Eustatius",
        "St. Kitts", "St. Martin", "Tortuga", "Trinidad", "Vera Cruz", "Villa Hermosa"
    ];

    readonly List<Supply> supplies = [];
    readonly List<Action<Game>> refreshers = []; // show the game values in the window
    readonly List<(CheckBox Box, Action<Game> Hold)> holds = []; // repeated while the box is checked
    readonly List<(Keys Key, Action Action)> hotkeys = []; // all with Ctrl
    readonly Label status = new() { Padding = new Padding(4, 0, 0, 0) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    bool hotkeysActive;
    Game? game;

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    MainForm()
    {
        Text = "GTI Pirates! Trainer";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var tabs = new TabControl { Location = new Point(6, 6) };
        AddPage(tabs, "Character", Group("Supplies", CreateSuppliesPanel()), Group("Character", CreateCharacterPanel()),
            Group("Specialists", CreateSpecialistsPanel()), Group("Special items", CreateItemsPanel()));
        AddPage(tabs, "Sailing and battles", Group("Flagship and fleet", CreateFleetPanel()), Group("Sailing map", CreateMapPanel()),
            Group("Ship battle", CreateBattlePanel()), Group("Duels, dancing and land battles", CreateFightsPanel()));
        AddPage(tabs, "World", Group("War and peace", CreateRelationsPanel()), Group("Towns and quests", CreateWorldPanel()));

        // A TabControl has no AutoSize, so fit it to the largest page.
        var sizes = tabs.TabPages.Cast<TabPage>().Select(page => page.Controls[0].PreferredSize).ToList();
        tabs.ClientSize = new Size(sizes.Max(size => size.Width) + 12, sizes.Max(size => size.Height) + 34);
        Controls.Add(tabs);
        status.SetBounds(tabs.Left, tabs.Bottom + 4, tabs.Width, 22);
        Controls.Add(status);

        timer.Tick += (_, _) => UpdateGame();
        timer.Start();
        UpdateGame();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        try
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("GTI_PiratesTrainer"); // GitHub refuses requests without one
            using var release = JsonDocument.Parse(
                await client.GetStringAsync("https://api.github.com/repos/WarezCrawler/PiratesGTI_Mod/releases/latest"));
            string tag = release.RootElement.GetProperty("tag_name").GetString()!;
            if (Version.Parse(tag.TrimStart('v')) > typeof(MainForm).Assembly.GetName().Version)
                status.Controls.Add(new Label { Text = $"Update available: {tag}", AutoSize = true, Dock = DockStyle.Right });
        }
        catch (Exception)
        {
            // The trainer also works without internet, so do not show an error.
        }
    }

    // ---- Pages ----

    TableLayoutPanel CreateSuppliesPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 5 };
        AddSupply(panel, "Gold", Game.Gold, 10_000_000);
        AddSupply(panel, "Food", Game.Food, 30_000);
        AddSupply(panel, "Crew", Game.Crew, 30_000);
        AddSupply(panel, "Cannons", Game.Cannons, 30_000);
        AddSupply(panel, "Luxuries", Game.Luxuries, 30_000);
        AddSupply(panel, "Goods", Game.Goods, 30_000);
        AddSupply(panel, "Spice", Game.Spice, 30_000);
        AddSupply(panel, "Sugar", Game.Sugar, 30_000);
        AddSupply(panel, "Personal wealth", Game.Wealth, 10_000_000);
        return panel;
    }

    TableLayoutPanel CreateCharacterPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 3 };
        var ageInput = new NumericUpDown { Minimum = 18, Maximum = 60, Width = 50 };
        // Use the event, because reading Value on each timer tick would correct a number while you type it.
        int age = 18;
        ageInput.ValueChanged += (_, _) => age = (int)ageInput.Value;
        panel.Controls.Add(RowLabel("Age"));
        panel.Controls.Add(ageInput);
        panel.Controls.Add(Button("Set age", g => g.SetAge(age)));
        AddWide(panel, Hold("Immortal, stay at this age (Ctrl+L)", Keys.L, g => g.SetAge(age)));

        for (int i = 0; i < Nations.Length; i++)
        {
            int rank = Game.Ranks + i * 2, standing = Game.Standings + i * 2;
            panel.Controls.Add(RowLabel(Nations[i]));
            panel.Controls.Add(Choice(RankNames, g => g.ReadShort(rank), (g, value) => g.Write(rank, (short)value)));
            panel.Controls.Add(Switch("Wanted", g => g.ReadShort(standing) < 0,
                (g, wanted) => g.Write(standing, (short)(wanted ? -5 : 0))));
        }

        AddWide(panel, Button("Duke of all nations", g =>
        {
            for (int i = 0; i < Nations.Length; i++)
                g.Write(Game.Ranks + i * 2, (short)(RankNames.Length - 1));
        }));

        panel.Controls.Add(RowLabel("Difficulty"));
        AddWide(panel, Choice(DifficultyNames, g => g.Read(Game.Difficulty), (g, value) => g.Write(Game.Difficulty, value)), 2);
        panel.Controls.Add(RowLabel("Speciality"));
        AddWide(panel, Choice(SpecialityNames, g => g.Read(Game.Speciality), (g, value) => g.Write(Game.Speciality, value)), 2);
        AddWide(panel, new Label { Text = "Ctrl+1 to 5: difficulty, Ctrl+6 to 0: speciality", AutoSize = true });
        for (int i = 0; i < 5; i++)
        {
            int value = i;
            AddHotkey(Keys.D1 + i, g => g.Write(Game.Difficulty, value));
            AddHotkey(i < 4 ? Keys.D6 + i : Keys.D0, g => g.Write(Game.Speciality, value));
        }
        return panel;
    }

    TableLayoutPanel CreateSpecialistsPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        for (int i = 0; i < SpecialistNames.Length; i++)
        {
            int bit = 1 << i;
            panel.Controls.Add(Switch(SpecialistNames[i], g => (g.Read(Game.Specialists) & bit) != 0,
                (g, onBoard) => g.Write(Game.Specialists, onBoard ? g.Read(Game.Specialists) | bit : g.Read(Game.Specialists) & ~bit)));
        }

        panel.Controls.Add(Button("All specialists", g => g.Write(Game.Specialists, 0xFF)));
        panel.Controls.Add(Button("No specialists", g => g.Write(Game.Specialists, 0)));
        return panel;
    }

    TableLayoutPanel CreateItemsPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        for (int i = 0; i < ItemNames.Length; i++)
        {
            int address = Game.Items + i;
            // Checked = upgraded item, dash = normal item, empty = none.
            var item = new CheckBox { Text = ItemNames[i], AutoSize = true, AutoCheck = false };
            item.Click += (_, _) => game?.Write(address, (byte)(item.CheckState == CheckState.Checked ? 0 : 2));
            refreshers.Add(g => item.CheckState = (byte)g.Read(address) switch
            {
                0 => CheckState.Unchecked,
                1 => CheckState.Indeterminate,
                _ => CheckState.Checked
            });
            panel.Controls.Add(item);
        }

        // Fill the last cell of the odd row, so that the buttons share a row.
        panel.Controls.Add(new Label());
        panel.Controls.Add(Button("All items", g => SetAllItems(g, 2)));
        panel.Controls.Add(Button("No items", g => SetAllItems(g, 0)));
        return panel;
    }

    static void SetAllItems(Game game, byte level)
    {
        for (int i = 0; i < ItemNames.Length; i++)
            game.Write(Game.Items + i, level);
    }

    TableLayoutPanel CreateFleetPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        panel.Controls.Add(RowLabel("Flagship type"));
        panel.Controls.Add(Choice(ShipTypes, g => g.ReadShort(Game.FlagshipType), (g, value) => g.Write(Game.FlagshipType, (short)value)));
        panel.Controls.Add(Button("Repair flagship", g => g.RepairFlagship()));
        panel.Controls.Add(Hold("Keep repaired (also in battle)", null, g => g.RepairFlagship()));
        AddWide(panel, Button("All upgrades for all ships", g => g.UpgradeFleet()));
        AddWide(panel, Hold("Happy crew", null, g => g.KeepCrewHappy()));
        AddWide(panel, Button("Sink flagship...", g =>
        {
            if (MessageBox.Show(this, "Sink your flagship? You cannot undo this.", Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                g.SinkFlagship();
        }));
        return panel;
    }

    TableLayoutPanel CreateMapPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        var fast = Hold("Cruise fast (Ctrl+N)", Keys.N, g => g.SetMapSpeed(4000));
        var slow = Hold("Cruise slow (Ctrl+J)", Keys.J, g => g.SetMapSpeed(2000));
        fast.CheckedChanged += (_, _) => slow.Checked &= !fast.Checked;
        slow.CheckedChanged += (_, _) => fast.Checked &= !slow.Checked;
        AddWide(panel, fast);
        AddWide(panel, slow);
        AddWide(panel, Button("Speed boost (Ctrl+M)", g => g.BoostMapSpeed(2000), Keys.M));
        AddWide(panel, Button("Brake (Ctrl+B)", g =>
        {
            fast.Checked = slow.Checked = false;
            g.SetMapSpeed(0);
        }, Keys.B));

        var town = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        town.Items.AddRange(Towns);
        town.SelectedIndex = 0;
        AddWide(panel, new Label { Text = "Teleport to the sea near:", AutoSize = true, Margin = new Padding(3, 10, 3, 0) });
        panel.Controls.Add(town);
        panel.Controls.Add(Button("Teleport (Ctrl+.)", g => g.TeleportTo(town.SelectedIndex), Keys.OemPeriod));
        return panel;
    }

    TableLayoutPanel CreateBattlePanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        AddWide(panel, Hold("No reloading (Ctrl+R)", Keys.R, g => g.SkipReloading()));
        AddWide(panel, Hold("Training mode: enemy takes no damage", null, g => g.RepairEnemies()));
        panel.Controls.Add(Button("Enemy surrenders (Ctrl+W)", g => g.MakeEnemiesSurrender(), Keys.W));
        panel.Controls.Add(Button("Enemy sinks (Ctrl+Q)", g => g.SinkEnemies(), Keys.Q));
        panel.Controls.Add(Button("Small boost (Ctrl+Z)", g => g.BoostBattleSpeed(2000), Keys.Z));
        panel.Controls.Add(Button("Medium boost (Ctrl+X)", g => g.BoostBattleSpeed(5000), Keys.X));
        panel.Controls.Add(Button("Large boost (Ctrl+C)", g => g.BoostBattleSpeed(15000), Keys.C));
        panel.Controls.Add(Button("Brake (Ctrl+V)", g => g.SetBattleSpeed(100), Keys.V));
        return panel;
    }

    TableLayoutPanel CreateFightsPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        panel.Controls.Add(Button("Win duel (Ctrl+T)", g => g.WinDuel(), Keys.T));
        panel.Controls.Add(PatchSwitch("Perfect dance (Ctrl+D)", Game.PerfectDance, Keys.D));
        panel.Controls.Add(Hold("Land battle: unlimited moves", null, g => g.KeepLandMoves()));
        panel.Controls.Add(Button("Win land battle (Ctrl+I)", g => g.WinLandBattle(), Keys.I));
        return panel;
    }

    TableLayoutPanel CreateRelationsPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        for (int i = 0; i < Nations.Length; i++)
        for (int j = i + 1; j < Nations.Length; j++)
        {
            int nation = i, other = j;
            panel.Controls.Add(RowLabel($"{Nations[i]} and {Nations[j]}"));
            panel.Controls.Add(Choice(RelationNames, g => g.GetRelation(nation, other) + 1,
                (g, value) => g.SetRelation(nation, other, value - 1)));
        }
        return panel;
    }

    TableLayoutPanel CreateWorldPanel()
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
        panel.Controls.Add(PatchSwitch("Rich shops: merchants can always pay", Game.RichShops, null));
        panel.Controls.Add(Button("Find all lost relatives", g => g.Write(Game.RelativesFound, (short)4)));
        panel.Controls.Add(Button("Find all lost cities", g => g.Write(Game.CitiesFound, (short)4)));
        panel.Controls.Add(Button("Become the no. 1 pirate",
            g => g.Write(Game.TotalPlunder, Math.Max(g.Read(Game.TotalPlunder), 1_000_000))));
        return panel;
    }

    // ---- Building blocks ----

    static void AddPage(TabControl tabs, string title, params GroupBox[] groups)
    {
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        layout.Controls.AddRange(groups);
        var page = new TabPage(title) { UseVisualStyleBackColor = true };
        page.Controls.Add(layout);
        tabs.TabPages.Add(page);
    }

    static GroupBox Group(string title, Control content)
    {
        var group = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        content.Location = new Point(8, 22);
        group.Controls.Add(content);
        return group;
    }

    static Label RowLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    static void AddWide(TableLayoutPanel panel, Control control, int? columns = null)
    {
        panel.Controls.Add(control);
        panel.SetColumnSpan(control, columns ?? panel.ColumnCount);
    }

    void AddHotkey(Keys key, Action<Game> action) => hotkeys.Add((key, () =>
    {
        if (game != null)
            action(game);
    }));

    Button Button(string text, Action<Game> action, Keys? hotkey = null)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) =>
        {
            if (game != null)
                action(game);
        };
        if (hotkey is Keys key)
            AddHotkey(key, action);
        return button;
    }

    /// <summary>A check box that repeats an action while it is checked.</summary>
    CheckBox Hold(string text, Keys? hotkey, Action<Game> action)
    {
        var box = new CheckBox { Text = text, AutoSize = true };
        holds.Add((box, action));
        if (hotkey is Keys key)
            hotkeys.Add((key, () => box.Checked = !box.Checked));
        return box;
    }

    /// <summary>A check box that shows and changes a state in the game.</summary>
    CheckBox Switch(string text, Func<Game, bool> read, Action<Game, bool> write)
    {
        var box = new CheckBox { Text = text, AutoSize = true, AutoCheck = false };
        box.Click += (_, _) =>
        {
            if (game != null)
                write(game, !read(game));
        };
        refreshers.Add(g => box.Checked = read(g));
        return box;
    }

    CheckBox PatchSwitch(string text, CodePatch[] patches, Keys? hotkey)
    {
        if (hotkey is Keys key)
            AddHotkey(key, g => g.SetPatched(patches, !g.IsPatched(patches)));
        return Switch(text, g => g.IsPatched(patches), (g, on) => g.SetPatched(patches, on));
    }

    ComboBox Choice(string[] names, Func<Game, int> read, Action<Game, int> write)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        box.Items.AddRange(names);
        // This event only fires for a choice by the user, not when a refresher shows the game value.
        box.SelectionChangeCommitted += (_, _) =>
        {
            if (game != null)
                write(game, box.SelectedIndex);
        };
        refreshers.Add(g =>
        {
            if (!box.DroppedDown)
                box.SelectedIndex = Math.Clamp(read(g), 0, names.Length - 1);
        });
        return box;
    }

    void AddSupply(TableLayoutPanel panel, string name, int address, int maximum)
    {
        var supply = new Supply(
            address,
            new Label { Text = "-", Width = 80, Anchor = AnchorStyles.Left },
            new StepInput { Minimum = -maximum, Maximum = maximum, Width = 100 },
            new CheckBox { Text = "Lock", AutoSize = true, Anchor = AnchorStyles.Left });
        // The input is a change to the current value; a negative number subtracts.
        var add = Button("Add", g =>
        {
            if (!g.TryRead(address, out int current))
                return;
            supply.LockedValue = Math.Clamp(current + (int)supply.Input.Value, 0, maximum);
            g.Write(address, supply.LockedValue);
        });
        // Lock holds the value the game has now; Add changes the locked value.
        supply.Lock.CheckedChanged += (_, _) =>
        {
            if (supply.Lock.Checked && game?.TryRead(address, out supply.LockedValue) != true)
                supply.Lock.Checked = false;
        };

        supplies.Add(supply);
        panel.Controls.Add(RowLabel(name));
        panel.Controls.Add(supply.Current);
        panel.Controls.Add(supply.Input);
        panel.Controls.Add(add);
        panel.Controls.Add(supply.Lock);
    }

    // ---- Connection to the game ----

    void UpdateGame()
    {
        if (game?.HasExited == true)
        {
            game.Dispose();
            game = null;
            // A lock must not carry its value over to another career.
            foreach (var supply in supplies)
                supply.Lock.Checked = false;
        }

        if (game == null)
        {
            game = Game.TryAttach(out string message);
            status.Text = message;
        }

        UpdateHotkeys();

        foreach (var supply in supplies)
        {
            if (supply.Lock.Checked)
                game?.Write(supply.Address, supply.LockedValue);
            supply.Current.Text = game != null && game.TryRead(supply.Address, out int value) ? value.ToString("N0") : "-";
        }

        if (game == null)
            return;
        foreach (var (box, hold) in holds)
        {
            if (box.Checked)
                hold(game);
        }
        foreach (var refresh in refreshers)
            refresh(game);
    }

    // The hotkeys only exist while the game has the focus, so Ctrl+C and others keep working elsewhere.
    void UpdateHotkeys()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out int focused);
        bool active = game != null && focused == game.ProcessId;
        if (active == hotkeysActive)
            return;
        hotkeysActive = active;
        for (int i = 0; i < hotkeys.Count; i++)
        {
            if (active)
                RegisterHotKey(Handle, i, ModControl | ModNoRepeat, (int)hotkeys[i].Key);
            else
                UnregisterHotKey(Handle, i);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && (int)m.WParam < hotkeys.Count)
        {
            hotkeys[(int)m.WParam].Action();
            SystemSounds.Asterisk.Play();
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        game?.SetPatched(Game.OwnAge, false);
        game?.SetPatched(Game.PerfectDance, false);
        game?.SetPatched(Game.RichShops, false);
        base.OnFormClosed(e);
    }

    const int WmHotkey = 0x312, ModControl = 0x2, ModNoRepeat = 0x4000;

    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
}

/// <summary>Number box with a step of 1, or 10 with Shift, 100 with Ctrl and 1000 with Shift+Ctrl.</summary>
sealed class StepInput : NumericUpDown
{
    public override void UpButton()
    {
        SetStep();
        base.UpButton();
    }

    public override void DownButton()
    {
        SetStep();
        base.DownButton();
    }

    void SetStep() => Increment = (ModifierKeys & (Keys.Shift | Keys.Control)) switch
    {
        Keys.Shift => 10,
        Keys.Control => 100,
        Keys.Shift | Keys.Control => 1000,
        _ => 1
    };
}
