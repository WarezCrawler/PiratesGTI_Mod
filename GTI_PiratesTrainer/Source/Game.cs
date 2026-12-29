using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

/// <summary>A change of code bytes in the running game, with the original bytes to undo it.</summary>
public sealed record CodePatch(int Address, byte[] Original, byte[] Patched);

/// <summary>Reads and writes the memory of the running game (Steam version 1.0.2.0).</summary>
public sealed class Game : IDisposable
{
    // The exe has no ASLR, so these addresses are the same on every start.
    // See TECHNICAL.md for how each address was found.
    public const int Crew = 0x869AB0;
    public const int Gold = 0x869AB4;
    public const int Food = 0x869AB8;
    public const int Luxuries = 0x869ABC;
    public const int Goods = 0x869AC0;
    public const int Spice = 0x869AC4;
    public const int Sugar = 0x869AC8;
    public const int Cannons = 0x869ACC;
    public const int Wealth = 0x869B14;

    // Used for the age (this value + 18) and for the calendar year, so do not write it.
    const int YearsAtSea = 0x85A140;

    public const int Difficulty = 0x85A158; // 0 = Apprentice to 4 = Swashbuckler
    public const int Speciality = 0x8CA92C; // 0-4: Fencing, Gunnery, Navigation, Medicine, Wit and Charm

    // One short per nation: Spain, England, France, Holland.
    public const int Ranks = 0x869A88;    // 0 = none, 1 = Letter of Marque, 2-9 = Captain to Duke
    public const int Standings = 0x869A78; // negative = price on your head, in thousands of gold

    // One byte per item: 0 = none, 1 = normal, 2 = upgraded.
    public const int Items = 0x869B20;

    // One bit per specialist, 0xFF = all eight.
    public const int Specialists = 0x869B34;

    public const int RelativesFound = 0x869B1C; // short, 4 = all
    public const int CitiesFound = 0x869B1E;    // short, 4 = all
    public const int TotalPlunder = 0x861FF8;   // decides the place in the pirate top 10

    const int MonthsAtSea = 0x869A76; // short, lowers the mood of the crew

    // Relations between nations: int[8, 8], 1 = war, 0 = neutral, -1 = peace treaty.
    const int Relations = 0x85A168;

    // Ship table: one record of 0x45C bytes per ship, the flagship is the first record.
    const int ShipSize = 0x45C;
    const int ShipCount = 0x869AD0;            // short
    public const int FlagshipType = 0x8142F8;  // short
    const int FlagshipX = 0x814304;            // map tile * 1,000,000
    const int FlagshipY = 0x814308;
    const int FlagshipSpeed = 0x814310;        // knots * 100 - 50
    const int FlagshipSailDamage = 0x814318;   // short, percent
    const int FlagshipHullDamage = 0x81431A;   // short, percent
    const int ShipUpgrades = 0x814324;         // short, one bit per upgrade

    // Ship battle: one record of 0x4A8 bytes per ship. You are 0, the enemies are 4 and 5.
    const int BattleShipSize = 0x4A8;
    const int BattleSpeed = 0x8BC478;
    const int BattleHullDamage = 0x8BC490;
    const int BattleSailDamage = 0x8BC494;
    const int BattleReload = 0x8BC4A4;
    const int BattleFlags = 0x8BC4CC;          // 2 = takes part
    static readonly int[] EnemyShips = { 4, 5 };

    // Duel: the opponent loses when this is 0.
    const int DuelOpponentCrew = 0x72CD64;

    // Land battle: units of 0x14C bytes, the first 16 are yours.
    const int LandResult = 0x8CA974;           // positive = you win
    const int LandSide = 0x8CA960;             // 0 = your turn
    const int LandUnit = 0x8CA95C;             // selected unit, -1 = none
    const int LandMoves = 0x86EA04;            // short, moves left
    const int LandUnitSize = 0x14C;

    // Towns: 32 bytes each, position in map tiles. The map holds one byte per tile, 0 = open sea.
    const int Towns = 0x860B68;
    const int TownSize = 0x20;
    const int SeaMap = 0x7B10A0;
    const int SeaMapStride = 0x125;

    // The sea nearest to these towns is a lake or the Pacific, so search from the Caribbean coast instead.
    static (int X, int Y)? CoastFor(int town) => town switch
    {
        11 => (188, 59), // Gran Granada
        23 => (229, 36), // Panama: Puerto Bello
        _ => null
    };

    // Every dance step counts as correct.
    public static readonly CodePatch[] PerfectDance =
    {
        new(0x41754C, new byte[] { 0x0F, 0x84, 0x90, 0, 0, 0 }, new byte[] { 0xE9, 0x91, 0, 0, 0, 0x90 })
    };

    // Merchants buy without looking at their gold, and do not lose gold.
    public static readonly CodePatch[] RichShops =
    {
        new(0x4DFF8C, new byte[] { 0x7C, 0x60 }, new byte[] { 0x90, 0x90 }),
        new(0x4DFFE1, new byte[] { 0x29, 0x55, 0x10 }, new byte[] { 0x90, 0x90, 0x90 }),
        new(0x4DE0AB, new byte[] { 0x7C, 0x30 }, new byte[] { 0x90, 0x90 }),
        new(0x4DE0D2, new byte[] { 0x29, 0x55, 0x10 }, new byte[] { 0x90, 0x90, 0x90 })
    };

    // Unused bytes between two functions. SetAge puts code here that returns YearsAtSea plus an offset.
    const int AgeCode = 0x404893;

    // The places that use YearsAtSea as the age call AgeCode instead. The calendar is not changed.
    public static readonly CodePatch[] OwnAge =
    {
        new(0x4048A7, new byte[] { 0xA1, 0x40, 0xA1, 0x85, 0 }, new byte[] { 0xE8, 0xE7, 0xFF, 0xFF, 0xFF }), // health
        new(0x443D9B, new byte[] { 0xA1, 0x40, 0xA1, 0x85, 0 }, new byte[] { 0xE8, 0xF3, 0x0A, 0xFC, 0xFF }), // status
        new(0x456DD8, new byte[] { 0xA1, 0x40, 0xA1, 0x85, 0 }, new byte[] { 0xE8, 0xB6, 0xDA, 0xFA, 0xFF })  // retirement
    };

    // This instruction operand holds the address of Cannons in the supported version.
    const int VersionCheck = 0x461CE8;

    const int VmOperation = 0x8, VmRead = 0x10, VmWrite = 0x20, QueryLimited = 0x1000;

    readonly Process process;
    readonly IntPtr handle;

    Game(Process process, IntPtr handle)
    {
        this.process = process;
        this.handle = handle;
    }

    public bool HasExited => process.HasExited;

    public int ProcessId => process.Id;

    /// <summary>Returns null and a reason when the game cannot be used.</summary>
    public static Game? TryAttach(out string status)
    {
        var found = Process.GetProcessesByName("Pirates!");
        if (found.Length == 0)
        {
            status = "Game not running";
            return null;
        }

        var handle = OpenProcess(VmOperation | VmRead | VmWrite | QueryLimited, false, found[0].Id);
        if (handle == IntPtr.Zero)
        {
            status = "No access to the game. If it runs as administrator, run the trainer as administrator too.";
            return null;
        }

        var game = new Game(found[0], handle);
        if (!game.TryRead(VersionCheck, out int operand) || operand != Cannons)
        {
            game.Dispose();
            status = "Game is still starting, or is not version 1.0.2.0";
            return null;
        }

        status = "Connected";
        return game;
    }

    public bool TryRead(int address, out int value)
    {
        var buffer = new byte[4];
        bool ok = ReadProcessMemory(handle, (IntPtr)address, buffer, (IntPtr)4, out _);
        value = BitConverter.ToInt32(buffer, 0);
        return ok;
    }

    public int Read(int address)
    {
        TryRead(address, out int value);
        return value;
    }

    public short ReadShort(int address) => (short)Read(address);

    public bool Write(int address, int value) => WriteBytes(address, BitConverter.GetBytes(value));

    public bool Write(int address, short value) => WriteBytes(address, BitConverter.GetBytes(value));

    public bool Write(int address, byte value) => WriteBytes(address, new[] { value });

    /// <summary>Sets the age without a change to the calendar. You grow older from there.</summary>
    public void SetAge(int age)
    {
        if (!TryRead(YearsAtSea, out int years))
            return;
        // mov eax, [YearsAtSea]; add eax, offset; ret
        byte[] code = [0xA1, .. BitConverter.GetBytes(YearsAtSea), 0x05, .. BitConverter.GetBytes(age - 18 - years), 0xC3];
        if (!HasBytes(AgeCode, code) && !WriteBytes(AgeCode, code))
            return;
        if (!IsPatched(OwnAge))
            SetPatched(OwnAge, true);
    }

    // ---- Fleet and map ----

    /// <summary>Repairs the flagship on the map and in a ship battle.</summary>
    public void RepairFlagship()
    {
        Write(FlagshipSailDamage, (short)0);
        Write(FlagshipHullDamage, (short)0);
        Write(BattleSailDamage, 0);
        Write(BattleHullDamage, 0);
    }

    public void UpgradeFleet()
    {
        int count = Math.Clamp((int)ReadShort(ShipCount), 1, 8);
        for (int i = 0; i < count; i++)
            Write(ShipUpgrades + i * ShipSize, (short)0xFF);
    }

    public void SinkFlagship() => Write(FlagshipHullDamage, (short)999);

    /// <summary>The game counts the difference to (4 - difficulty) months against the mood.</summary>
    public void KeepCrewHappy() => Write(MonthsAtSea, (short)Math.Clamp(4 - Read(Difficulty), 0, 4));

    public void SetMapSpeed(int speed) => Write(FlagshipSpeed, speed);

    public void BoostMapSpeed(int extra) => Write(FlagshipSpeed, Read(FlagshipSpeed) + extra);

    /// <summary>Moves the flagship to the open sea nearest to a town.</summary>
    public bool TeleportTo(int town)
    {
        var (townX, townY) = CoastFor(town) ?? (Read(Towns + town * TownSize), Read(Towns + town * TownSize + 4));
        for (int distance = 1; distance <= 15; distance++)
        for (int x = townX - distance; x <= townX + distance; x++)
        for (int y = townY - distance; y <= townY + distance; y++)
        {
            bool onEdge = Math.Abs(x - townX) == distance || Math.Abs(y - townY) == distance;
            if (!onEdge || !IsOpenSea(x, y))
                continue;
            Write(FlagshipSpeed, 0);
            return Write(FlagshipX, x * 1_000_000 + 500_000) && Write(FlagshipY, y * 1_000_000 + 500_000);
        }
        return false;
    }

    // True when the tile and all tiles around it are open sea.
    bool IsOpenSea(int x, int y)
    {
        if (x < 1 || y < 1 || y > SeaMapStride - 2)
            return false;
        for (int column = x - 1; column <= x + 1; column++)
        {
            var tiles = ReadBytes(SeaMap + column * SeaMapStride + y - 1, 3);
            if (tiles == null || tiles.Any(tile => tile != 0))
                return false;
        }
        return true;
    }

    // ---- World ----

    public int GetRelation(int nation, int other) => Read(Relations + (nation * 8 + other) * 4);

    public void SetRelation(int nation, int other, int relation)
    {
        Write(Relations + (nation * 8 + other) * 4, relation);
        Write(Relations + (other * 8 + nation) * 4, relation);
    }

    // ---- Battles ----

    public void SetBattleSpeed(int speed) => Write(BattleSpeed, speed);

    public void BoostBattleSpeed(int extra) => Write(BattleSpeed, Read(BattleSpeed) + extra);

    public void SkipReloading() => Write(BattleReload, 0);

    public void RepairEnemies() => ForEachEnemy(offset =>
    {
        // Leave a ship alone that is already sinking.
        if (Read(BattleHullDamage + offset) >= 100)
            return;
        Write(BattleHullDamage + offset, 0);
        Write(BattleSailDamage + offset, 0);
    });

    public void MakeEnemiesSurrender() => ForEachEnemy(offset => Write(BattleSailDamage + offset, 100));

    public void SinkEnemies() => ForEachEnemy(offset =>
    {
        if (Read(BattleHullDamage + offset) < 100)
            Write(BattleHullDamage + offset, 100);
    });

    void ForEachEnemy(Action<int> action)
    {
        foreach (int ship in EnemyShips)
        {
            int offset = ship * BattleShipSize;
            if ((Read(BattleFlags + offset) & 2) != 0)
                action(offset);
        }
    }

    public void WinDuel() => Write(DuelOpponentCrew, 0);

    public void WinLandBattle() => Write(LandResult, 1);

    public void KeepLandMoves()
    {
        int unit = Read(LandUnit);
        if (Read(LandSide) != 0 || unit < 0 || unit > 15)
            return;
        int address = LandMoves + unit * LandUnitSize;
        // 0 means that the turn of this unit is over.
        if (ReadShort(address) is > 0 and < 10)
            Write(address, (short)10);
    }

    // ---- Code patches ----

    public bool IsPatched(CodePatch[] patches) => patches.All(p => HasBytes(p.Address, p.Patched));

    /// <summary>Does nothing when the code in memory is not what the trainer expects.</summary>
    public void SetPatched(CodePatch[] patches, bool patched)
    {
        if (!patches.All(p => HasBytes(p.Address, p.Original) || HasBytes(p.Address, p.Patched)))
            return;
        foreach (var p in patches)
            WriteBytes(p.Address, patched ? p.Patched : p.Original);
    }

    bool HasBytes(int address, byte[] expected) => ReadBytes(address, expected.Length)?.SequenceEqual(expected) == true;

    byte[]? ReadBytes(int address, int count)
    {
        var buffer = new byte[count];
        return ReadProcessMemory(handle, (IntPtr)address, buffer, (IntPtr)count, out _) ? buffer : null;
    }

    bool WriteBytes(int address, byte[] bytes) =>
        WriteProcessMemory(handle, (IntPtr)address, bytes, (IntPtr)bytes.Length, out _);

    public void Dispose()
    {
        CloseHandle(handle);
        process.Dispose();
    }

    [DllImport("kernel32")] static extern IntPtr OpenProcess(int access, bool inherit, int processId);
    [DllImport("kernel32")] static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);
    [DllImport("kernel32")] static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr written);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
}
