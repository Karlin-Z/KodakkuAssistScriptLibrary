// 绝欧精装 Reborn 自动头标。与原版共用绘图逻辑，请只启用其中一个版本。
using System;
using KodakkuAssist.Module.GameEvent;
using KodakkuAssist.Script;
using KodakkuAssist.Module.GameEvent.Struct;
using KodakkuAssist.Module.Draw;
using KodakkuAssist.Data;
using KodakkuAssist.Module.Draw.Manager;
using KodakkuAssist.Module.GameOperate;
using KodakkuAssist.Module.GameEvent.Types;
using KodakkuAssist.Extensions;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Numerics;
using Newtonsoft.Json;
using System.Linq;
using System.Runtime.CompilerServices;
using Dalamud.Utility.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;
using System.ComponentModel;
using static KodakkuAssist.Module.GameOperate.MarkType;

namespace UsamisKodakku.Scripts._06_EndWalker.TopRebornAutoMark;

[ScriptType(name: Name, territorys: [1122], guid: "7ea7a966-5e92-4576-849a-73bbc8be7c43",
    version: Version, author: "Usami & shizunana", note: NoteStr, updateInfo: UpdateInfo)]

public class TopReborn
{
    const string NoteStr =
        $"""
        v{Version}
        绘图基于 Usami 的绝欧精装 Reborn 0.0.0.21，原作 Karlin、Meva。请勿与原版同时启用。
        自动头标由 shizunana 整合，参考莫灵喵（MLM）v2.2 和阿洛（MnFeN）的宝宝椅（BBY）U6b v0.10.3。
        P1 线塔共用 MLM。P4 不发标。P5 一运 MLM 六标，BBY 八标，BBY 二运斜米。
        头标输出默认关闭。仅本地只给自己显示，全队模式会向队伍发标。
        全队模式只开一人，关闭其他标记器。队列 MT ST H1 H2 D1 D2 D3 D4。
        开怪前 /e toptest 测试排序，/e topclear 清标。全队清标会清掉所有头标。
        """;

    const string UpdateInfo =
        $"""
         {Version}
         首次发布独立自动头标版。支持 MLM、BBY 两种方案，默认关闭头标输出。
         """;

    private const string Name = "绝欧精装 Reborn 自动头标";
    private const string Version = "0.0.0.1";
    private const string DebugVersion = "a";

    public const bool Debugging = false;

    private int _runId = 0;

    public static readonly Vector3 Center = new Vector3(100, 0, 100);
    private readonly object _stateLock = new();
    // 各机制在 _stateLock 内复用；异步绘图只读取已发布的求解结果。
    private readonly PriorityDict _pd = new();
    // 各 Part 在自己的文件中扩展此容器。
    private partial class RuntimeParams { }
    private RuntimeParams _top = new();

    [UserSetting("启用方法设置中带*的特殊功能")]
    public bool SpecialMode { get; set; } = false;

    public void Init(ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            ResetMlm(sa);
            _runId++;
            _top = new RuntimeParams();
            _pd.Init("初始化");
        }
        DrawTools.ResetLifecycle();
        ResetSupportUnitVisibility(sa);
        sa.Method.RemoveDraw(".*");
        sa.Method.ClearFrameworkUpdateAction(this);
        sa.DebugMsg($"脚本 {Name} v{Version}{DebugVersion} 完成初始化，_runId {_runId}");
    }

    private void ResetSupportUnitVisibility(ScriptAccessory sa)
    {
        const uint SUPPORTER_DATAID = 9020;
        var objEnums = sa.GetByDataId(SUPPORTER_DATAID);
        unsafe
        {
            foreach (var obj in objEnums)
            {
                sa.WriteVisible(obj, true);
            }
        }
    }

    [ScriptMethod(name: "测试项：参数初始化", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: Debugging)]
    public void 参数初始化(Event ev, ScriptAccessory sa)
    {
        Init(sa);
    }

    [ScriptMethod(name: "测试项：展示优先级表格", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: Debugging)]
    public void 展示优先级表格(Event ev, ScriptAccessory sa)
    {
        sa.DebugMsg(_pd.ShowPriorities());
    }

    [ScriptMethod(name: "测试项：临时测试", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: Debugging)]
    public void 临时测试(Event ev, ScriptAccessory sa)
    {
        var rot = 119.74815f.DegToRad();
        var startRegion = rot.RadianToRegion(12, 8, isDiagDiv: true);
        var safeRegion = (startRegion + 3) % 12;     // 某个安全区角度
        sa.DebugMsg($"炮区域：{startRegion}，某个安全区区域：{safeRegion}");
    }

    private async Task<bool> WaitUntilConditions(
        Func<bool>[] conditions,
        int timeoutMs = 2000,
        int intervalMs = 50)
    {
        var runId = _runId;
        if (intervalMs <= 0) throw new ArgumentOutOfRangeException(nameof(intervalMs));
        var remaining = timeoutMs;
        while (true)
        {
            lock (_stateLock)
            {
                if (_runId != runId) return false;
                if (conditions.All(condition => condition()))
                    return true;
            }
            if (remaining <= 0) return false;
            var delay = Math.Min(remaining, intervalMs);
            await Task.Delay(delay);
            remaining -= delay;
        }
    }

    private static readonly List<string> Role = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];

    private partial class RuntimeParams
    {
        public double 当前阶段 = 0;
    }


    public enum MlmMode { 关闭, 仅本地, 全队 }

    public enum MarkerPlan { MLM, BBY }

    [UserSetting("一标八方案（BBY 含 MLM 线塔，P4 均不标）")]
    public MarkerPlan MarkPlan { get; set; } = MarkerPlan.MLM;

    private MlmMode _markOutput = MlmMode.关闭;
    [UserSetting("头标输出")]
    public MlmMode MarkOutput {
        get => _markOutput;
        set => _markOutput = value is MlmMode.仅本地 or MlmMode.全队 ? value : MlmMode.关闭;
    }

    private enum MlmPhase { None, Loop, Pantokrator, PartySynergy, Transition, Monitor, Delta, Sigma, Omega }

    // 下标固定为 MT ST H1 H2 D1 D2 D3 D4。窗口以对象身份隔离同一机制的不同尝试。
    private static readonly int[] Thd = [0, 1, 2, 3, 4, 5, 6, 7];
    private static readonly int[] Htdh = [2, 0, 1, 4, 5, 6, 7, 3];
    private static readonly MarkType[] Attacks = [Attack1, Attack2, Attack3, Attack4, Attack5];
    private static readonly MarkType[] Binds = [Bind1, Bind2, Bind3, Square];

    private sealed class MlmWindow
    {
        public MlmPhase Phase;
        public MlmMode Mode;
        public MarkerPlan Plan;
        public bool Bby => Plan == MarkerPlan.BBY;
        public readonly Dictionary<int, int> Partners = [];
        public readonly HashSet<int> NearLine = [];
        public bool Eye, MonitorCast;
        public int Batch;
        public uint[] Party = [];
        public bool HasMarks;
        public bool Invalid;
        public int WorldWave;
        public readonly HashSet<string> Started = [];
        public readonly int[] Groups = new int[8]; // 麻将或索尼，1..4
        public readonly HashSet<int> Selected = []; // 分摊、小电视、八方点名
        public bool? Remote;
        public readonly HashSet<int> Spread = [];
        public readonly HashSet<int> Stack = [];
        public readonly List<(DateTime At, int Source, int Target)> Lines = [];
        public readonly HashSet<int> Gained = [];
        public int Near = -1, Far = -1, NextNear = -1, NextFar = -1;
        public int[] Energy = new int[8];
        public int[] Stops = [];
    }

    private MlmWindow _mlm = new();

    private bool MlmOwns(MlmPhase phase) => _mlm.Phase == phase && _mlm.Mode != MlmMode.关闭;

    private MlmWindow _sortTest = new();
    private static readonly MarkType[] SortTestMarks =
        [Stop1, Stop2, Bind1, Bind2, Attack1, Attack2, Attack3, Attack4];

    private static void TestEcho(ScriptAccessory sa, string message)
    {
        sa.Log.Debug("[绝欧测试] " + message);
        try { sa.Method.SendChat("/e [绝欧测试] " + message); }
        catch (Exception ex) { sa.Log.Error(ex.Message); }
    }

    private bool ClearSortTest(ScriptAccessory sa)
    {
        var test = _sortTest;
        if (!test.HasMarks) return false;
        if (test.Mode != MarkOutput || !test.Party.SequenceEqual(sa.Data.PartyList)) return false;
        sa.Method.MarkClear(test.Mode == MlmMode.仅本地);
        _sortTest = new();
        return true;
    }

    private void EndSortTest(ScriptAccessory sa)
    {
        try { ClearSortTest(sa); }
        catch (Exception ex) { sa.Log.Error($"测试清标失败 {ex.Message}"); }
        finally { _sortTest = new(); }
    }

    [ScriptMethod(name: "MLM_小队排序测试", eventType: EventTypeEnum.Chat,
        eventCondition: ["Type:Echo"], userControl: false)]
    public void SortTestCommand(Event ev, ScriptAccessory sa)
    {
        var cmd = ev["Message"]?.Trim().ToLowerInvariant();
        if (cmd is not ("toptest" or "topclear")) return;
        var mode = MarkOutput;
        var runId = _runId;
        _ = sa.Method.RunOnMainThreadAsync(() =>
        {
            lock (_stateLock)
            {
                try
                {
                    if (runId != _runId || mode != MarkOutput) return;
                    if (cmd == "topclear")
                    {
                        if (!_sortTest.HasMarks) { TestEcho(sa, "没有待清除的测试标记"); return; }
                        TestEcho(sa, ClearSortTest(sa) ? "已请求清除测试标记" : "模式或队列已变化，未清标");
                        return;
                    }
                    if (mode is not (MlmMode.仅本地 or MlmMode.全队))
                    { TestEcho(sa, "头标输出已关闭"); return; }
                    if (_mlm.Phase != MlmPhase.None)
                    { TestEcho(sa, "机制进行中，请在开怪前测试"); return; }
                    if (_sortTest.HasMarks)
                    { TestEcho(sa, "已有测试，请先 /e topclear"); return; }
                    var party = sa.Data.PartyList.ToArray();
                    if (party.Length != 8 || party.Distinct().Count() != 8 ||
                        !party.Contains(sa.Data.Me) || party.Any(id => id is 0 or 0xE0000000))
                    { TestEcho(sa, "需要包含自己的完整八人队伍"); return; }
                    foreach (uint id in party)
                    {
                        if (sa.Data.Objects.SearchById(id) is not Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter pc ||
                            (pc.StatusFlags & Dalamud.Game.ClientState.Objects.Enums.StatusFlags.InCombat) != 0)
                        { TestEcho(sa, "队员未加载或已进战，请在开怪前测试"); return; }
                    }
                    var test = _sortTest = new MlmWindow { Mode = mode, Party = party };
                    for (int i = 0; i < party.Length; i++)
                    {
                        sa.Method.Mark(party[i], SortTestMarks[i], mode == MlmMode.仅本地);
                        test.HasMarks = true;
                    }
                    TestEcho(sa, $"{mode} · 你是 {Role[Array.IndexOf(party, sa.Data.Me)]} · MT/ST 禁1/2 · H1/H2 锁1/2 · D1–D4 攻1–4 · /e topclear 清标");
                }
                catch (Exception ex)
                {
                    sa.Log.Error($"小队排序测试异常 {ex.Message}");
                    TestEcho(sa, "操作未完成，请查看日志；残留测试标可用 /e topclear 清除");
                }
            }
        });
    }

    private void ResetMlm(ScriptAccessory sa)
    {
        EndSortTest(sa);
        var old = _mlm;
        _mlm = new();
        ClearMlm(sa, old);
    }

    private void ClearMlm(ScriptAccessory sa, MlmWindow w)
    {
        if (!w.HasMarks) return;
        w.HasMarks = false;
        if (w.Mode is not (MlmMode.全队 or MlmMode.仅本地)) return;
        // MarkClear(false) 会清全队，换队后绝不向新队发清标。
        if (w.Mode == MlmMode.全队 && !w.Party.SequenceEqual(sa.Data.PartyList)) return;
        try { sa.Method.MarkClear(w.Mode == MlmMode.仅本地); }
        catch (Exception ex) { sa.Log.Error($"{w.Plan} {w.Phase} 清标失败 {ex.Message}"); }
    }

    private void BeginMlm(ScriptAccessory sa, MlmPhase phase)
    {
        if (_mlm.Phase == phase) return;
        var old = _mlm;
        ResetMlm(sa);
        if (phase == MlmPhase.None || MarkOutput is not (MlmMode.仅本地 or MlmMode.全队)) return;
        var party = sa.Data.PartyList.ToArray();
        if (party.Length != 8 || party.Distinct().Count() != 8 || party.Any(id => id is 0 or 0xE0000000))
        {
            sa.Log.Error($"{MarkPlan} {phase} 队列不完整，跳过本轮");
            return;
        }
        var w = new MlmWindow { Phase = phase, Mode = MarkOutput, Plan = MarkPlan, Party = party };
        if ((phase is MlmPhase.Sigma or MlmPhase.Omega) && party.SequenceEqual(old.Party))
            w.Energy = (int[])old.Energy.Clone();
        _mlm = w;

        switch (phase)
        {
            case MlmPhase.Loop:
                int[] times = [7000, 17000, 26000, 36000];
                foreach (int round in Enumerable.Range(0, 4))
                    Later(sa, w, times[round], () => MarkLoop(sa, w, round));
                break;
            case MlmPhase.Pantokrator when !w.Bby:
                Later(sa, w, 38000, () => ClearMlm(sa, w));
                break;
            case MlmPhase.Omega when !w.Bby:
                Later(sa, w, 40000, () => ClearMlm(sa, w));
                Later(sa, w, 44000, () => MarkWorld(sa, w, 4));
                break;
        }
    }

    private bool CurrentMlm(ScriptAccessory sa, MlmWindow w)
    {
        if (w != _mlm || w.Phase == MlmPhase.None) return false;
        if (w.Mode == MarkOutput && w.Plan == MarkPlan && w.Party.SequenceEqual(sa.Data.PartyList)) return true;
        ResetMlm(sa);
        return false;
    }

    private void Later(ScriptAccessory sa, MlmWindow w, int ms, System.Action action)
    {
        sa.Method.RunDelayed(ms, () =>
        {
            lock (_stateLock)
            {
                if (CurrentMlm(sa, w)) action();
            }
        });
    }

    private static void SkipMlm(ScriptAccessory sa, MlmWindow w, string reason)
    {
        sa.Log.Error($"{w.Plan} {w.Phase} 跳过标记，{reason}");
    }

    private readonly record struct Sign(int Slot, MarkType Type, int Delay = 0);

    // 一批先验证再下发。把相同延时的标记放在同一个回调里，保持 ACT 逐条发出的顺序。
    private void Issue(ScriptAccessory sa, MlmWindow w, System.Action<ScriptAccessory, uint, uint> record,
        params Sign[] signs)
    {
        if (!CurrentMlm(sa, w)) return;
        if (w.Invalid || signs.Length == 0 || signs.Any(s => s.Slot is < 0 or > 7)
            || signs.Select(s => s.Slot).Distinct().Count() != signs.Length
            || signs.Select(s => s.Type).Distinct().Count() != signs.Length)
        {
            SkipMlm(sa, w, "目标缺失或冲突");
            return;
        }
        foreach (var group in signs.GroupBy(s => s.Delay))
        {
            void Send()
            {
                if (w.Invalid) return;
                try
                {
                    foreach (var sign in group)
                    {
                        uint id = w.Party[sign.Slot];
                        if (w.Mode != MarkOutput || w.Plan != MarkPlan) return;
                        if (w.Mode is MlmMode.仅本地 or MlmMode.全队)
                            sa.Method.Mark(id, sign.Type, w.Mode == MlmMode.仅本地);
                        else return;
                        w.HasMarks = true;
                        record?.Invoke(sa, MarkerId(sign.Type), id);
                    }
                }
                catch (Exception ex)
                {
                    w.Invalid = true;
                    sa.Log.Error($"{w.Plan} {w.Phase} 发标中断 {ex.Message}");
                    ClearMlm(sa, w);
                }
            }
            if (group.Key == 0) Send();
            else Later(sa, w, group.Key, Send);
        }
    }

    // Reborn 的 Id0() 把 Marker 的十进制文本按十六进制读，例如禁止2 是 "10" -> 0x10。
    private static uint MarkerId(MarkType type) => type switch
    {
        Attack1 => 1, Attack2 => 2, Attack3 => 3, Attack4 => 4, Attack5 => 5,
        Bind1 => 6, Bind2 => 7, Bind3 => 8, Stop1 => 9, Stop2 => 0x10,
        Square => 0x11, Circle => 0x12,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    [ScriptMethod(name: "MLM_读条与清标", eventType: EventTypeEnum.StartCasting,
        eventCondition: ["ActionId:regex:^(31491|31499|31550|31573|31588|31595|31596|31617|31624|32788|32789|31643|31644|31649)$"], userControl: false)]
    public void MlmCast(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            switch (ev.ActionId)
            {
                case 31491: BeginMlm(sa, MlmPhase.Loop); break;
                case 31499: BeginMlm(sa, MlmPhase.Pantokrator); break;
                case 31550: BeginMlm(sa, MlmPhase.PartySynergy); break;
                case 31588: BeginMlm(sa, MlmPhase.Monitor); break;
                case 31595 or 31596:
                    if (_mlm.Bby && MlmOwns(MlmPhase.Monitor) && CurrentMlm(sa, _mlm))
                    {
                        _mlm.MonitorCast = true;
                        TryBbyMonitor(sa, _mlm);
                    }
                    break;
                case 31624: BeginMlm(sa, MlmPhase.Delta); break;
                case 32788: BeginMlm(sa, MlmPhase.Sigma); break;
                case 32789: BeginMlm(sa, MlmPhase.Omega); break;
                case 31643 or 31644:
                    var w = _mlm;
                    if (MlmOwns(MlmPhase.Omega) && w.Started.Add("三传"))
                    {
                        if (w.Bby)
                        {
                            Later(sa, w, 12500, () => BbyWorld(sa, w, 3));
                            Later(sa, w, 28400, () => BbyWorld(sa, w, 4));
                        }
                        else Later(sa, w, 14400, () => MarkWorld(sa, w, 3));
                    }
                    break;
                case 31573 or 31617 or 31649: ResetMlm(sa); break;
            }
        }
    }

    [ScriptMethod(name: "MLM_转场与二传", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(31507|31534|31604)$"], userControl: false)]
    public void MlmEffect(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (ev.ActionId == 31507)
            {
                BeginMlm(sa, MlmPhase.Transition);
                return;
            }
            var w = _mlm;
            if (w.Bby)
            {
                if (ev.ActionId == 31534 && MlmOwns(MlmPhase.Sigma) && CurrentMlm(sa, w) && w.Started.Add("二传"))
                    BbyWorld(sa, w, 2);
                return;
            }
            if (ev.ActionId != 31604 || !MlmOwns(MlmPhase.Sigma) || !w.Party.Contains((uint)ev.TargetId) || !w.Started.Add("二传")) return;
            Later(sa, w, 11000, () => ClearMlm(sa, w));
            Later(sa, w, 13200, () => MarkWorld(sa, w, 2));
        }
    }

    [ScriptMethod(name: "MLM_机制状态", eventType: EventTypeEnum.StatusAdd,
        eventCondition: ["StatusID:regex:^(3004|3005|3006|3451|3510|3424|3495|3496|3497|3425|3426|3427|3428|3452|3453|3442|3443|3444)$"], userControl: false)]
    public void MlmStatus(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            var w = _mlm;
            if (!CurrentMlm(sa, w)) return;
            int slot = Array.IndexOf(w.Party, (uint)ev.TargetId);
            if (slot < 0) return;
            if (w.Bby && w.Phase != MlmPhase.Loop)
            {
                BbyStatus(sa, ev, w, slot);
                return;
            }
            switch (w.Phase)
            {
                case MlmPhase.Loop or MlmPhase.Pantokrator:
                    int group = ev.StatusId switch { 3004 => 1, 3005 => 2, 3006 => 3, 3451 => 4, _ => 0 };
                    if (group != 0) w.Groups[slot] = group;
                    if (w.Phase == MlmPhase.Pantokrator && ev.StatusId == 3510 && w.Started.Add("全能"))
                        Later(sa, w, 700, () => MarkPairs(sa, w));
                    break;
                case MlmPhase.PartySynergy when ev.StatusId is 3427 or 3428:
                    w.Remote = ev.StatusId == 3428;
                    break;
                case MlmPhase.Transition when ev.StatusId is 3425 or 3426:
                    bool spread = ev.StatusId == 3425;
                    var set = spread ? w.Spread : w.Stack;
                    if (!set.Add(slot) || set.Count != 1) return;
                    Later(sa, w, 200, () => MarkTransition(sa, w, spread ? 1 : 2));
                    if (spread) Later(sa, w, 800, () => MarkTransition(sa, w, 3));
                    break;
                case MlmPhase.Monitor when ev.StatusId is 3452 or 3453:
                    if (w.Selected.Add(slot) && w.Selected.Count == 1)
                        Later(sa, w, 700, () => MarkMonitor(sa, w));
                    break;
                case MlmPhase.Delta or MlmPhase.Sigma or MlmPhase.Omega:
                    CollectWorld(sa, ev, w, slot);
                    break;
            }
        }
    }

    [ScriptMethod(name: "MLM_索尼与点名", eventType: EventTypeEnum.TargetIcon,
        eventCondition: ["Id:regex:^(01A[0-3]|0064|00F4)$"], userControl: false)]
    public void MlmIcon(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            var w = _mlm;
            if (w.Phase is not (MlmPhase.PartySynergy or MlmPhase.Sigma) || !CurrentMlm(sa, w)) return;
            int slot = Array.IndexOf(w.Party, (uint)ev.TargetId);
            if (slot < 0) return;
            uint icon = ev.Id0();
            int group = icon switch { 0x1A0 => 1, 0x1A3 => 2, 0x1A1 => 3, 0x1A2 => 4, _ => 0 };
            if (w.Bby)
            {
                if (w.Phase == MlmPhase.PartySynergy)
                {
                    if (group != 0) w.Groups[slot] = group;
                    else if (icon == 0x64) w.Selected.Add(slot);
                    TryBbySony(sa, w);
                }
                else if (icon == 0xF4 && w.Selected.Add(slot)) TryBbySigma(sa, w);
                return;
            }
            if (group != 0)
            {
                w.Groups[slot] = group;
                if (w.Phase == MlmPhase.PartySynergy && group == 1 && w.Started.Add("索尼"))
                {
                    Later(sa, w, 700, () => MarkPairs(sa, w));
                    Later(sa, w, 13700, () => ClearMlm(sa, w));
                }
            }
            else if (icon == 0x64 && w.Phase == MlmPhase.PartySynergy)
            {
                if (!w.Selected.Add(slot) || w.Selected.Count != 1) return;
                Later(sa, w, 1500, () => MarkExchange(sa, w));
                Later(sa, w, 10000, () => ClearMlm(sa, w));
            }
            else if (icon == 0xF4 && w.Phase == MlmPhase.Sigma && w.Selected.Add(slot) && w.Selected.Count == 1)
                Later(sa, w, 700, () => MarkSigma(sa, w));
        }
    }

    // MLM 5 / 12 / 42。麻将 1234 和索尼 ○×△□ 复用同一套二人分组。
    private static int[][] Pairs(MlmWindow w)
    {
        int[] order = w.Phase == MlmPhase.Sigma ? Thd : Htdh;
        return Enumerable.Range(1, 4)
            .Select(n => order.Where(i => w.Groups[i] == n).ToArray()).ToArray();
    }

    private void MarkLoop(ScriptAccessory sa, MlmWindow w, int round)
    {
        var pairs = Pairs(w);
        if (pairs.Any(p => p.Length != 2))
        {
            SkipMlm(sa, w, "循环程序麻将不完整");
            return;
        }
        var towers = pairs[round];
        var lines = pairs[(round + 2) % 4];
        Issue(sa, w, null, new(towers[0], Attack1), new(towers[1], Attack2),
            new(lines[0], Stop1), new(lines[1], Stop2));
    }

    private void MarkPairs(ScriptAccessory sa, MlmWindow w)
    {
        var pairs = Pairs(w);
        if (pairs.Any(p => p.Length != 2) || (w.Phase == MlmPhase.PartySynergy && w.Remote == null))
        {
            SkipMlm(sa, w, "缺少双人组或远近状态");
            return;
        }
        var signs = new List<Sign>();
        for (int i = 0; i < 4; i++) signs.Add(new(pairs[i][0], Attacks[i]));
        for (int i = 0; i < 4; i++) signs.Add(new(pairs[w.Remote == true ? 3 - i : i][1], Binds[i]));
        Issue(sa, w, null, signs.ToArray());
    }

    // MLM 63–68。交换的两人，去左侧拿攻击1，去右侧拿锁链1。
    private void MarkExchange(ScriptAccessory sa, MlmWindow w)
    {
        var pairs = Pairs(w);
        if (w.Selected.Count != 2 || pairs.Any(p => p.Length != 2) || w.Remote == null)
        {
            SkipMlm(sa, w, "分摊、索尼或远近状态不完整");
            return;
        }
        var hit = pairs.Where(p => p.Any(w.Selected.Contains)).ToArray();
        if (hit.Length != 2) return;
        bool left = w.Selected.Contains(hit[0][0]);
        if (left != w.Selected.Contains(hit[1][0])) return;
        var swap = hit[!left && w.Remote == true ? 0 : 1];
        Issue(sa, w, null, new(swap[1], Attack1), new(swap[0], Bind1));
    }

    // MLM 76–78。先检查三组互斥，防止半套头标进入转场的备用排序。
    private void MarkTransition(ScriptAccessory sa, MlmWindow w, int group)
    {
        if (w.Spread.Count != 4 || w.Stack.Count != 2 || w.Spread.Overlaps(w.Stack))
        {
            SkipMlm(sa, w, "转场需要四分散、二分摊");
            return;
        }
        var signs = group switch
        {
            1 => Thd.Where(w.Spread.Contains).Select((i, n) => new Sign(i, Attacks[n])),
            2 => Thd.Where(w.Stack.Contains).Select((i, n) => new Sign(i, Binds[n])),
            _ => Thd.Where(i => !w.Spread.Contains(i) && !w.Stack.Contains(i))
                .Select((i, n) => new Sign(i, n == 0 ? Stop1 : Stop2))
        };
        Issue(sa, w, RecordTransition, signs.ToArray());
    }

    // MLM 140 / 145 / 146。点名和无点名各自按 HTDH 排序。
    private void MarkMonitor(ScriptAccessory sa, MlmWindow w)
    {
        if (w.Selected.Count != 3)
        {
            SkipMlm(sa, w, "小电视点名不足或重复");
            return;
        }
        var signs = Htdh.Where(w.Selected.Contains).Select((i, n) => new Sign(i, Binds[n]))
            .Concat(Htdh.Where(i => !w.Selected.Contains(i)).Select((i, n) => new Sign(i, Attacks[n])));
        Issue(sa, w, RecordMonitor, signs.ToArray());
    }

    // MLM 211–214。C8 两条线保留来源→目标顺序。只对第一组包含 D3 的组合交换组号。
    [ScriptMethod(name: "MLM_一运近线", eventType: EventTypeEnum.Tether, eventCondition: ["Id:00C8"], userControl: false)]
    public void MlmDeltaLine(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            var w = _mlm;
            if (w.Bby || !MlmOwns(MlmPhase.Delta) || !CurrentMlm(sa, w)) return;
            int a = Array.IndexOf(w.Party, (uint)ev.SourceId);
            int b = Array.IndexOf(w.Party, (uint)ev.TargetId);
            if (a < 0 || b < 0 || a == b) return;
            if (ev.Id0() != 0xC8) return;
            if (w.Lines.Any(p => (p.Source == a && p.Target == b) || (p.Source == b && p.Target == a))) return;
            w.Lines.Add((ev.DateTime, a, b));
            if (w.Lines.Count == 1) Later(sa, w, 500, () => MarkDelta(sa, w));
        }
    }

    private void MarkDelta(ScriptAccessory sa, MlmWindow w)
    {
        // 按事件时间排序，时间相同时保留脚本收到两条线的顺序。
        int[] line = w.Lines.OrderBy(pair => pair.At)
            .SelectMany(pair => new[] { pair.Source, pair.Target }).ToArray();
        if (line.Length != 4 || line.Distinct().Count() != 4 || w.Near < 0 || w.Far < 0 ||
            w.Near == w.Far || line.Contains(w.Near) || line.Contains(w.Far))
        {
            SkipMlm(sa, w, "一运近线和世界点名不匹配");
            return;
        }
        int offset = line[0] == 6 || line[1] == 6 ? 2 : 0;
        Issue(sa, w, RecordDelta, line.Select((slot, n) => new Sign(slot, Attacks[(n + offset) % 4])).ToArray());
    }

    // MLM 201–206。单点名组把无点名者提到首位，双点名组保持 THD。
    private void MarkSigma(ScriptAccessory sa, MlmWindow w)
    {
        var pairs = Pairs(w);
        if (w.Selected.Count != 6 || pairs.Any(p => p.Length != 2))
        {
            SkipMlm(sa, w, "二运八方需要六个点名和四对索尼");
            return;
        }
        var free = Thd.Where(i => !w.Selected.Contains(i)).ToArray();
        var both = pairs.Where(p => p.All(w.Selected.Contains)).ToArray();
        if (both.Length != 2)
        {
            SkipMlm(sa, w, "无点名者落在同一组");
            return;
        }
        int g1 = w.Groups[free[0]] - 1, g2 = w.Groups[free[1]] - 1;
        int partner1 = pairs[g1].Single(i => i != free[0]);
        int partner2 = pairs[g2].Single(i => i != free[1]);
        // 205 的顺序动作每项 +10ms，保留四种图形各自的条件槽位。
        int a = w.Groups[both[0][0]] - 1, b = w.Groups[both[1][0]] - 1;
        Issue(sa, w, RecordSigma,
            new(free[0], Attack1), new(free[1], Bind1, 10),
            new(partner1, Circle, 20 + 10 * g1), new(partner2, Attack4, 60 + 10 * g2),
            new(both[0][0], Attack2, 100 + 10 * a), new(both[1][0], Attack3, 100 + 10 * b),
            new(both[1][1], Bind2, 140 + 10 * (3 - b)), new(both[0][1], Bind3, 140 + 10 * (3 - a)));
    }

    private void CollectWorld(ScriptAccessory sa, Event ev, MlmWindow w, int slot)
    {
        if (ev.StatusId == 3444)
        {
            // 优先读 D74 实际层数。日志未提供层数时按 MLM 219 累加，每轮每人至多一次。
            bool first = w.Gained.Add(slot);
            uint count = ev.StatusStackCount;
            if (count is < 1 or > 3) count = ev.StatusParam;
            if (count is >= 1 and <= 3) w.Energy[slot] = Math.Max(w.Energy[slot], (int)count);
            else if (first && w.Energy[slot] < 3) w.Energy[slot]++;
            return;
        }
        if (ev.StatusId is not (3442 or 3443)) return;
        bool near = ev.StatusId == 3442;
        bool next = false;
        if (w.Phase == MlmPhase.Omega)
        {
            uint ms = ev.DurationMilliseconds();
            next = ms is >= 49000 and <= 51000;
            if (!next && (ms < 31000 || ms > 33000)) return;
        }
        ref int world = ref (next ? ref (near ? ref w.NextNear : ref w.NextFar)
                                  : ref (near ? ref w.Near : ref w.Far));
        if (world == slot) return;
        if (world != -1)
        {
            w.Invalid = true;
            SkipMlm(sa, w, "同一世界出现多个目标");
            return;
        }
        world = slot;
        if (w.Bby) return;
        if (w.Phase == MlmPhase.Delta)
        {
            Issue(sa, w, RecordDelta, new Sign(slot, near ? Bind2 : Bind1));
            return;
        }
        if (!near || next) return;
        // MLM 181 / 224 的候选列表有自己的锁定时间，不能用四传前的新层数倒推。
        Later(sa, w, w.Phase == MlmPhase.Sigma ? 3000 : 300, () => ChooseStops(sa, w));
    }

    private static void ChooseStops(ScriptAccessory sa, MlmWindow w)
    {
        bool second = w.Phase == MlmPhase.Sigma;
        int[] worlds = second ? [w.Near, w.Far] : [w.Near, w.Far, w.NextNear, w.NextFar];
        if (worlds.Contains(-1) || worlds.Distinct().Count() != worlds.Length || w.Energy.Sum() != (second ? 6 : 12))
        {
            SkipMlm(sa, w, "远近世界或潜能量记录不完整");
            return;
        }
        // 二传按原表只查到 D2。三传先选持有四传世界的二层，再从无世界二层中补齐。
        w.Stops = second
            ? Thd.Take(6).Where(i => w.Energy[i] == 1 && !worlds.Contains(i)).Take(2).ToArray()
            : Thd.Where(i => w.Energy[i] == 2 && i != w.Near && i != w.Far)
                .OrderByDescending(i => i == w.NextNear || i == w.NextFar).Take(2).ToArray();
    }

    // MLM 178–183 / 225–228 / 261–265。延时相对本批第一枚头标，攻击号按 THD 补齐。
    private void MarkWorld(ScriptAccessory sa, MlmWindow w, int wave)
    {
        int near = wave == 4 ? w.NextNear : w.Near;
        int far = wave == 4 ? w.NextFar : w.Far;
        var stops = wave == 4 ? Thd.Where(i => w.Energy[i] == 3).ToArray() : w.Stops;
        if (near < 0 || far < 0 || near == far || stops.Length != 2 || stops.Contains(near) || stops.Contains(far)
            || w.Energy.Sum() != wave * 6 - 6)
        {
            SkipMlm(sa, w, $"第 {wave} 传世界、禁止位或潜能量不完整");
            return;
        }
        var rest = Thd.Where(i => i != near && i != far && !stops.Contains(i)).ToArray();
        if (wave == 2 && _top.当前阶段 == 5.21)
        {
            // 原脚本在可关闭的踩塔绘图里转阶段。关掉该图时也要能接收二传头标。
            _pd.Init("P5二传");
            _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);
            _top.当前阶段 = 5.25;
        }
        System.Action<ScriptAccessory, uint, uint> record = wave switch
        {
            2 => RecordSigmaWorld, 3 => RecordOmega, _ => RecordOmegaWorld
        };
        List<Sign> signs = wave switch
        {
            2 => [new(near, Bind2), new(far, Bind1, 10), new(stops[0], Stop1, 100), new(stops[1], Stop2, 200)],
            3 => [new(stops[0], Stop1), new(stops[1], Stop2, 10), new(near, Bind2, 100), new(far, Bind1, 150)],
            _ => [new(stops[0], Stop1), new(stops[1], Stop2), new(near, Bind2, 200), new(far, Bind1, 210)]
        };
        for (int n = 0; n < rest.Length; n++)
        {
            int delay = wave switch { 2 => 300 + 10 * rest[n], 3 => 400 + 10 * rest[n], _ => 300 };
            signs.Add(new(rest[n], Attacks[n], delay));
        }
        Issue(sa, w, record, signs.ToArray());
    }

    // U6b 0.10.3 国服默认。仅循环程序走 MLM 定时器。清标绑定批次，防止八方清掉二传。
    private void BbyClearAfter(ScriptAccessory sa, MlmWindow w, int ms)
    {
        int batch = ++w.Batch;
        Later(sa, w, ms, () => { if (w.Batch == batch) ClearMlm(sa, w); });
    }

    private void BbyStatus(ScriptAccessory sa, Event ev, MlmWindow w, int slot)
    {
        switch (w.Phase)
        {
            case MlmPhase.Pantokrator when ev.StatusId is 3424 or 3495 or 3496 or 3497:
                // D60 / DA7-9 依持续时间分成四对，同组按 HTDH。
                uint ms = ev.DurationMilliseconds();
                if (ms == 0 || w.Started.Contains("全能")) return;
                w.Groups[slot] = (int)Math.Round(ms / 1000d);
                var durations = w.Groups.Distinct().OrderBy(x => x).ToArray();
                if (durations.Contains(0) || durations.Length != 4 || durations.Any(x => w.Groups.Count(y => y == x) != 2)) return;
                w.Started.Add("全能");
                var ordered = Htdh.OrderBy(i => w.Groups[i]).ToArray();
                Issue(sa, w, null, ordered.Select((i, n) => new Sign(i, n % 2 == 0 ? Attacks[n / 2] : Binds[n / 2])).ToArray());
                BbyClearAfter(sa, w, 30000);
                break;
            case MlmPhase.PartySynergy when ev.StatusId is 3427 or 3428:
                w.Remote ??= ev.StatusId == 3428;
                TryBbySony(sa, w);
                break;
            case MlmPhase.Transition when ev.StatusId is 3425 or 3426:
                (ev.StatusId == 3425 ? w.Spread : w.Stack).Add(slot);
                if (w.Spread.Count != 4 || w.Stack.Count != 2 || !w.Started.Add("转场")) return;
                var players = Thd.Where(w.Spread.Contains).Concat(Thd.Where(w.Stack.Contains))
                    .Concat(Thd.Where(i => !w.Spread.Contains(i) && !w.Stack.Contains(i))).ToArray();
                if (players.Length != 8) { SkipMlm(sa, w, "转场点名冲突"); return; }
                MarkType[] marks = [Attack1, Attack2, Attack3, Attack4, Bind1, Bind2, Stop1, Stop2];
                Issue(sa, w, RecordTransition, players.Select((i, n) => new Sign(i, marks[n])).ToArray());
                BbyClearAfter(sa, w, 14000);
                break;
            case MlmPhase.Monitor when ev.StatusId is 3452 or 3453:
                w.Selected.Add(slot);
                TryBbyMonitor(sa, w);
                break;
            case MlmPhase.Sigma when ev.StatusId is 3427 or 3428:
                w.Remote ??= ev.StatusId == 3428;
                TryBbySigma(sa, w);
                break;
            case MlmPhase.Delta or MlmPhase.Sigma or MlmPhase.Omega when ev.StatusId is 3442 or 3443 or 3444:
                CollectWorld(sa, ev, w, slot);
                if (w.Phase == MlmPhase.Delta) TryBbyDelta(sa, w);
                break;
        }
    }

    [ScriptMethod(name: "BBY_眼睛出现", eventType: EventTypeEnum.EnvControl, eventCondition: ["Id:regex:^0002[0-9A-Fa-f]{4}$"], userControl: false)]
    public void BbyEye(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            var w = _mlm;
            if (!w.Bby || w.Phase is not (MlmPhase.PartySynergy or MlmPhase.Delta) ||
                !CurrentMlm(sa, w) || w.Eye || ev.Index() is < 1 or > 8) return;
            w.Eye = true;
            if (w.Phase == MlmPhase.PartySynergy) TryBbySony(sa, w);
            else
            {
                TryBbyDelta(sa, w);
                Later(sa, w, 500, () => TryBbyDelta(sa, w, true));
            }
        }
    }

    private void TryBbySony(ScriptAccessory sa, MlmWindow w)
    {
        if (!w.Eye || w.Remote == null || w.Groups.Contains(0)) return;
        var pairs = Pairs(w);
        if (pairs.Any(p => p.Length != 2)) return;
        if (w.Started.Add("索尼"))
        {
            MarkPairs(sa, w);
            BbyClearAfter(sa, w, 23000);
        }
        if (w.Selected.Count != 2 || !w.Started.Add("换位")) return;
        // 同侧下方那一对交换原行的两个标记。远线右列自下向上排列。
        int[] left = Enumerable.Range(0, 4).Where(i => w.Selected.Contains(pairs[i][0])).ToArray();
        if (left.Length == 1) return;
        int row = left.Length == 2 ? left[1] : Enumerable.Range(0, 4)
            .Where(i => w.Selected.Contains(pairs[i][1])).OrderBy(i => w.Remote.Value ? -i : i).Last();
        Issue(sa, w, null, new(pairs[row][0], Binds[w.Remote.Value ? 3 - row : row]), new(pairs[row][1], Attacks[row]));
    }

    private void TryBbyMonitor(ScriptAccessory sa, MlmWindow w)
    {
        if (!w.MonitorCast || w.Selected.Count != 3 || !w.Started.Add("小电视")) return;
        MarkMonitor(sa, w);
        BbyClearAfter(sa, w, 11000);
    }

    [ScriptMethod(name: "BBY_一运与二运连线", eventType: EventTypeEnum.Tether,
        eventCondition: ["Id:regex:^00(C[89]|DE)$"], userControl: false)]
    public void BbyLine(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            var w = _mlm;
            if (!w.Bby || !CurrentMlm(sa, w)) return;
            uint id = ev.Id0();
            bool delta = w.Phase == MlmPhase.Delta && id is 0xC8 or 0xC9;
            bool sigma = w.Phase == MlmPhase.Sigma && id == 0xDE && w.Partners.Count < 6;
            if (!delta && !sigma) return;
            int a = Array.IndexOf(w.Party, (uint)ev.SourceId), b = Array.IndexOf(w.Party, (uint)ev.TargetId);
            if (a < 0 || b < 0 || a == b || w.Partners.ContainsKey(a) || w.Partners.ContainsKey(b)) return;
            w.Partners[a] = b;
            w.Partners[b] = a;
            if (id == 0xC8) { w.NearLine.Add(a); w.NearLine.Add(b); }
            if (delta) TryBbyDelta(sa, w);
            else TryBbySigma(sa, w);
        }
    }

    // U6b51. 眼睛出现后 500ms 用未连线队员按队列补缺，完整事件则立即发标。
    private void TryBbyDelta(ScriptAccessory sa, MlmWindow w, bool fill = false)
    {
        if (!w.Eye || w.Started.Contains("一运") || w.Invalid) return;
        if (!fill && (w.Near < 0 || w.Far < 0 || w.Partners.Count != 8)) return;
        if (fill && w.Partners.Count == 0 && w.Near < 0 && w.Far < 0)
        {
            SkipMlm(sa, w, "一运未收到任何连线和世界点名");
            return;
        }
        var partners = new Dictionary<int, int>(w.Partners);
        var free = new Queue<int>(Thd.Where(i => !partners.ContainsKey(i) && i != w.Near && i != w.Far));
        int near = w.Near, far = w.Far;
        if (near < 0 && !free.TryDequeue(out near)) return;
        if (far < 0 && !free.TryDequeue(out far)) return;
        if (near == far || w.NearLine.Contains(near) || w.NearLine.Contains(far)) return;
        foreach (int world in new[] { near, far })
        {
            if (partners.ContainsKey(world)) continue;
            if (!free.TryDequeue(out int mate)) return;
            partners[world] = mate;
            partners[mate] = world;
        }
        var nearLine = new HashSet<int>(w.NearLine);
        while (free.Count >= 2)
        {
            int a = free.Dequeue(), b = free.Dequeue();
            partners[a] = b;
            partners[b] = a;
            nearLine.Add(a);
            nearLine.Add(b);
        }
        if (nearLine.Count != 4 || partners.Count != 8 || partners[near] == far) return;
        int[] line = Thd.Where(i => nearLine.Contains(i) && i < partners[i])
            .SelectMany(i => new[] { i, partners[i] }).ToArray();
        if (line.Length != 4 || !w.Started.Add("一运")) return;
        if (fill) sa.Log.Debug("BBY 一运按剩余队列补全缺失点名");
        List<Sign> signs = [new(far, Bind1), new(partners[far], Stop1), new(near, Bind2), new(partners[near], Stop2)];
        signs.AddRange(line.Select((i, n) => new Sign(i, Attacks[n])));
        // Reborn 只统计六个头标。禁止标不能增加其 ActionCount。
        Issue(sa, w, (s, mark, target) =>
        {
            if (mark is 1 or 2 or 3 or 4 or 6 or 7) RecordDelta(s, mark, target);
        }, signs.ToArray());
        BbyClearAfter(sa, w, 47000);
    }

    // U6b52. 实际 00DE 连线，三对确定后补最后一对。按国服默认斜米发标。
    private void TryBbySigma(ScriptAccessory sa, MlmWindow w)
    {
        if (w.Started.Contains("二传") || w.Remote == null || w.Selected.Count != 6 ||
            w.Partners.Count != 6 || !w.Started.Add("八方")) return;
        var partners = new Dictionary<int, int>(w.Partners);
        int[] last = Thd.Where(i => !partners.ContainsKey(i)).ToArray();
        partners[last[0]] = last[1];
        partners[last[1]] = last[0];
        var order = new List<int>();
        foreach (int i in Thd.Where(i => !w.Selected.Contains(i)))
        {
            if (order.Contains(i)) { SkipMlm(sa, w, "八方两名无点名者同组"); return; }
            order.Add(i);
            order.Add(partners[i]);
        }
        foreach (int i in Thd)
        {
            if (order.Contains(i)) continue;
            order.Add(i);
            order.Add(partners[i]);
        }
        MarkType[] marks = [Attack1, Square, Bind1, Attack4, Attack2, Bind3, Attack3, Bind2];
        Issue(sa, w, RecordSigma, order.Select((i, n) => new Sign(i, marks[n])).ToArray());
        BbyClearAfter(sa, w, 9700);
    }

    // U6b52/53. 远近世界固定锁 1/2。二传按层数，三四传先分组再按队列重排。
    private void BbyWorld(ScriptAccessory sa, MlmWindow w, int wave)
    {
        int near = wave == 4 ? w.NextNear : w.Near;
        int far = wave == 4 ? w.NextFar : w.Far;
        if (near < 0 || far < 0 || near == far || (wave == 3 && (w.NextNear < 0 || w.NextFar < 0)) ||
            w.Energy.Sum() != 6 * (wave - 1))
        {
            SkipMlm(sa, w, $"第{wave}传世界或潜能量不完整");
            return;
        }
        var rest = Thd.Where(i => i != near && i != far).ToArray();
        var ranked = wave switch
        {
            2 => rest.OrderByDescending(i => w.Energy[i]),
            3 => rest.OrderByDescending(i => w.Energy[i] + (i == w.NextNear || i == w.NextFar ? 1 : 0) >= 3)
                     .ThenByDescending(i => w.Energy[i] == 2),
            _ => rest.OrderByDescending(i => w.Energy[i] >= 3)
        };
        var stops = ranked.Take(2).ToArray();
        if (wave != 2) Array.Sort(stops);
        int[] order = [far, near, .. stops, .. rest.Where(i => !stops.Contains(i))];
        MarkType[] marks = [Bind1, Bind2, Stop1, Stop2, Attack1, Attack2, Attack3, Attack4];
        var signs = order.Select((i, n) => new Sign(i, marks[n])).ToArray();
        w.WorldWave = wave;
        if (wave == 2 && _top.当前阶段 == 5.21)
        {
            _pd.Init("P5二传");
            _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);
            _top.当前阶段 = 5.25;
        }
        // BBY 发标时间与 Reborn 阶段切换可能前后相差几帧。只推迟交给绘图，不推迟发标。
        if (wave == 2) Issue(sa, w, RecordSigmaWorld, signs);
        else
        {
            Issue(sa, w, null, signs);
            if (w.HasMarks && !w.Invalid) RecordBbyOmega(sa, w, wave, signs, 0);
        }
        BbyClearAfter(sa, w, wave switch { 2 => 30000, 3 => 14000, _ => 18000 });
    }

    private void RecordBbyOmega(ScriptAccessory sa, MlmWindow w, int wave, Sign[] signs, int tries)
    {
        if (w.WorldWave != wave || w.Invalid) return;
        if (_top.当前阶段 == (wave == 3 ? 5.35 : 5.38))
        {
            foreach (var sign in signs)
            {
                if (wave == 3) RecordOmega(sa, MarkerId(sign.Type), w.Party[sign.Slot]);
                else RecordOmegaWorld(sa, MarkerId(sign.Type), w.Party[sign.Slot]);
            }
        }
        else if (tries < 60) Later(sa, w, 50, () => RecordBbyOmega(sa, w, wave, signs, tries + 1));
        else sa.Log.Error($"BBY 第{wave}传已发标，Reborn 阶段未就绪");
    }


    private partial class RuntimeParams
    {
        public readonly P1StateParams P1 = new();
    }

    #region P1A 循环程序

    [ScriptMethod(name: "———————— 《P1A 循环程序》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P1A_循环程序_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "*P1_欧米茄_透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31491"], userControl: Debugging)]
    public void P1_欧米茄_透明化(Event ev, ScriptAccessory sa)
    {
        if (!SpecialMode) return;
        if (sa.GetById(ev.SourceId) is not { } obj) return;
        if (obj.DataId != 15708) return;
        sa.AlphaModify(obj, 0.5f);
    }

    [ScriptMethod(name: "P1A_循环程序_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31491"], userControl: Debugging)]
    public void P1A_循环程序_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 1.1;
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
        _top.P1.BossId = ev.TargetId;
        _pd.Init("P1线塔");
        _pd.AddPriorities([2, 3, 1, 8, 4, 5, 6, 7]);    // 数值越低，代表优先级越高
    }

    [ScriptMethod(name: "P1A_循环程序_Buff记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3004|3005|3006|3451)$"], userControl: Debugging)]
    public void P1A_循环程序_Buff记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        if (ev.SourceId == 0x00000000) return;
        var idx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        var priVal = ev.StatusId switch
        {
            3004 => 10,
            3005 => 20,
            3006 => 30,
            3451 => 40,
            _ => 0
        };
        _pd.AddPriority(idx, priVal);
    }

    [ScriptMethod(name: "P1A_循环程序_塔收集", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["Operate:Add", "DataId:2013245"], userControl: Debugging)]
    public async void P1A_循环程序_塔收集(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        if (_top.P1.线塔轮次 != 0)
        {
            if (!await WaitUntilConditions([() => _top.P1.前一轮绘图清除完毕])) return;
        }

        lock (_stateLock)
        {
            var towerPos = ev.SourcePosition;
            var towerPriority = towerPos.GetRadian(Center).RadianToRegion(4, baseRegionIdx: 2, isDiagDiv: true, isCw: true);   // 以北为0，顺时针增加
            _top.P1.塔字典[towerPriority] = towerPos;
            // sa.DebugMsg($"在第 {_top.P1.线塔轮次} 轮收集到方位 {towerPriority} 的塔");
            if (_top.P1.塔字典.Count != 2) return;
            _top.P1.线塔轮次++;
            sa.DebugMsg($"线塔轮次增加 {_top.P1.线塔轮次} ");
            _top.P1.每轮塔收集完毕 = true;
            _top.P1.前一轮绘图清除完毕 = false;
        }
    }

    [ScriptMethod(name: "P1A_循环程序_集合提醒", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31491"], userControl: true)]
    public void P1A_循环程序_集合提醒(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        sa.Method.TextInfo("Boss背后集合", 2000);
        sa.Method.TTS("Boss背后集合");
    }

    [ScriptMethod(name: "P1A_循环程序_开始站位提醒", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3004|3005|3006|3451)$"])]
    public void P1A_循环程序_开始站位提醒(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        if (ev.TargetId != sa.Data.Me) return;

        var isFirstTether = ev.StatusId == 3006;
        sa.Method.TextInfo(isFirstTether ? "靠前接线" : "靠后", 3000);
        sa.Method.TTS(isFirstTether ? "靠前接线" : "靠后");
    }

    [ScriptMethod(name: "P1A_循环程序_清理绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3149[67])$"], suppress: 100, userControl: Debugging)]
    public void P1A_循环程序_清理绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;

        sa.DebugMsg($"清除循环程序绘图 Round {_top.P1.线塔轮次}");

        sa.Method.RemoveDraw($"P1_循环程序_R{_top.P1.线塔轮次}.*");
        _top.P1.塔字典 = new Dictionary<int, Vector3>();
        _top.P1.前一轮绘图清除完毕 = true;

        if (_top.P1.线塔轮次 < 4) return;
        sa.Method.RemoveDraw("P1_循环程序_接线范围_.*");
    }

    [ScriptMethod(name: "P1A_循环程序_线塔处理位置", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["Operate:Add", "DataId:2013245"], suppress: 500)]
    public async void P1A_循环程序_线塔处理位置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        var runId = _runId;
        if (!await WaitUntilConditions([() => _top.P1.每轮塔收集完毕])) return;
        int  myIndex      = sa.GetMyIndex();
        int  myPriVal     = _pd[myIndex];
        int  myTowerRound = myPriVal / 10;
        int  myLineRound  = (myTowerRound - 1 + 2) % 4 + 1;
        int  myPriority   = _pd.GetRankOfKey(myIndex);   // 升序排列，从0开始，偶数则优先级高，奇数则优先级低
        bool isHighPrior  = myPriority % 2 == 0;

        try
        {
            if (_top.P1.线塔轮次 == myTowerRound)
            {
                var myTower = isHighPrior ? _top.P1.塔字典.MinBy(kvp => kvp.Key) : _top.P1.塔字典.MaxBy(kvp => kvp.Key);
                // sa.DebugMsg($"现在是第 {_top.P1.线塔轮次} 轮线塔，是玩家的塔轮次，玩家需踩方位为 {myTower.Key} 的塔（以北为0，顺时针增加）");
                sa.DrawGuidance(myTower.Value, 0, 9000, $"P1_循环程序_R{_top.P1.线塔轮次}_塔站位", sa.Data.DefaultSafeColor);
                sa.DrawCircle(myTower.Value, 0, 9000, $"P1_循环程序_R{_top.P1.线塔轮次}_塔范围", 3f, sa.Data.DefaultSafeColor);
            }
            else if (_top.P1.线塔轮次 == myLineRound)
            {
                var myLineRegion = isHighPrior ? 0 : 3;
                while (_top.P1.塔字典.ContainsKey(myLineRegion))
                {
                    myLineRegion += isHighPrior ? 1 : -1;
                    if (myLineRegion is < 4 and > -1) continue;
                    sa.Log.Error($"没有找到玩家接线安全区");
                    return;
                }
                var myLinePos = new Vector3(100, 0, 85).RotateAndExtend(Center, myLineRegion * -90f.DegToRad());
                // sa.DebugMsg($"现在是第 {_top.P1.线塔轮次} 轮线塔，是玩家的线轮次，玩家需将线接到方位 {myLineRegion} （以北为0，顺时针增加）");
                sa.DrawGuidance(myLinePos, 0, 9000, $"P1_循环程序_R{_top.P1.线塔轮次}_线站位", sa.Data.DefaultSafeColor);
            }
            else
            {
                var tower1Safe = new Vector3(100, 0, 86).RotateAndExtend(Center, _top.P1.塔字典.First().Key * -90f.DegToRad());
                var tower2Safe = new Vector3(100, 0, 86).RotateAndExtend(Center, _top.P1.塔字典.Last().Key * -90f.DegToRad());
                sa.DrawGuidance(tower1Safe, 0, int.MaxValue, $"P1_循环程序_R{_top.P1.线塔轮次}_闲站位",
                    sa.Data.DefaultSafeColor, update: dp =>
                    {
                        if (runId != _runId || _top.当前阶段 != 1.1) return;
                        var pos = sa.Data.MyObject.Position;
                        dp.TargetPosition = Vector3.DistanceSquared(pos, tower1Safe) < Vector3.DistanceSquared(pos, tower2Safe)
                            ? tower1Safe : tower2Safe;
                    });

                if (_top.P1.线塔轮次 < myTowerRound)
                {
                    sa.DrawCircle(_top.P1.塔字典.First().Value, 0, 9000, $"P1_循环程序_R{_top.P1.线塔轮次}_塔1范围危险", 3f, sa.Data.DefaultDangerColor);
                    sa.DrawCircle(_top.P1.塔字典.Last().Value, 0, 9000, $"P1_循环程序_R{_top.P1.线塔轮次}_塔2范围危险", 3f, sa.Data.DefaultDangerColor);
                }

            }
        }
        finally
        {
            _top.P1.每轮塔收集完毕 = false;
        }
    }

    [ScriptMethod(name: "P1A_循环程序_接线标记", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31496)$", "TargetIndex:1"], suppress: 500)]
    public async void P1A_循环程序_接线标记(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        var runId = _runId;
        await WaitUntilConditions([() => _top.P1.每轮塔收集完毕], timeoutMs: 1000);
        if (runId != _runId || _top.当前阶段 != 1.1) return;

        int  myIndex      = sa.GetMyIndex();
        int  myPriVal     = _pd[myIndex];
        int  myTowerRound = myPriVal / 10;
        int  myLineRound  = (myTowerRound - 1 + 2) % 4 + 1;

        if (_top.P1.线塔轮次 != myLineRound) return;

        int  myPriority     = _pd.GetRankOfKey(myIndex);  // 升序排列，从0开始，偶数则优先级高，奇数则优先级低
        int  targetPriority = (myPriority - 2 + 8) % 8;             // 需要接线玩家的优先级Idx
        var  targetPartyIndex = _pd.GetEntryAtRank(targetPriority).Key;

        var dp = sa.DrawLine(ev.TargetId, sa.Data.PartyList[targetPartyIndex], 0, 9000,
            $"P1_循环程序_R{_top.P1.线塔轮次}_接线标记", 0, 5, 10, sa.Data.DefaultSafeColor, byY: true, draw: false);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp);

        // sa.DebugMsg($"玩家优先级升序序列为 {myPriority}，需接序列为 {targetPriority} {sa.GetPlayerJobByIndex(targetPartyIndex)} 的线");
    }

    [ScriptMethod(name: "P1A_循环程序_接线标记移除", eventType: EventTypeEnum.Tether, eventCondition: ["Id:0059"], userControl: Debugging)]
    public void P1A_循环程序_接线标记移除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;
        if (ev.SourceId != sa.Data.Me) return;
        sa.Method.RemoveDraw($"P1_循环程序_R{_top.P1.线塔轮次}_接线标记");
    }

    [ScriptMethod(name: "P1A_循环程序_接线玩家大圈绘图", eventType: EventTypeEnum.Tether, eventCondition: ["Id:0059"], userControl: true)]
    public void P1A_循环程序_接线玩家大圈绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.1) return;

        if (Interlocked.Exchange(ref _top.P1.接线圈已创建, 1) != 0) return;
        var runId = _runId;
        var bossId = _top.P1.BossId;
        foreach (var member in sa.Data.PartyList)
        {
            var index = sa.GetPlayerIdIndex(member);
            sa.DrawCircle(member, 0, int.MaxValue, $"P1_循环程序_接线范围_{index}", 0, sa.Data.DefaultDangerColor, update: dp =>
            {
                dp.Scale = Vector2.Zero;
                if (runId != _runId || _top.当前阶段 != 1.1) return;
                if (_top.P1.前一轮绘图清除完毕) return;

                if (!_pd.Entries.TryGetValue(index, out var entry) || entry.Value < 10) return;
                var lineRound = (entry.Value / 10 + 1) % 4 + 1;
                if (lineRound != _top.P1.线塔轮次) return;

                if (sa.GetById(member) is not IBattleChara player) return;
                if (Vector3.DistanceSquared(player.Position, Center) < 5f * 5f) return;

                var sources = sa.GetTetherSource(player, 0x59);
                if (sources.Count != 1 || sources[0] != bossId) return;

                dp.Scale = new Vector2(15);
            });
        }
    }

    #endregion P1A 循环程序

    #region P1B 全能之主

    [ScriptMethod(name: "———————— 《P1B 全能之主》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P1B_全能之主_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P1B_全能之主_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31499"], userControl: Debugging)]
    public void P1B_全能之主_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 1.2;
        _pd.Init("P1全能之主");
        _pd.AddPriorities([2, 3, 1, 8, 4, 5, 6, 7]);    // 数值越低，代表优先级越高
        _top.P1.全能之主轮次 = 1;
    }

    [ScriptMethod(name: "P1B_全能之主_Buff记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3004|3005|3006|3451)$"], userControl: Debugging)]
    public void P1B_全能之主_Buff记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        if (ev.SourceId == 0x00000000) return;
        var idx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        var priVal = ev.StatusId switch
        {
            3004 => 10,
            3005 => 20,
            3006 => 30,
            3451 => 40,
            _ => 0
        };
        _pd.AddPriority(idx, priVal);
    }

    [ScriptMethod(name: "P1B_全能之主_顺逆时针记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31501|32368)$"], userControl: Debugging)]
    public void P1B_全能之主_顺逆时针记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        if (_top.P1.全能之主顺逆时针判断完毕) return;

        const uint FIRST_FLAME = 31501;
        const uint REST_FLAME = 32368;

        lock (_top.P1)
        {
            if (ev.ActionId == FIRST_FLAME && _top.P1.全能之主第一次角度寄存 < -8)
            {
                _top.P1.全能之主第一次角度寄存 = ev.SourceRotation;
                sa.DebugMsg($"得到全能之主第一次角度寄存 {_top.P1.全能之主第一次角度寄存.RadToDeg()}");
                _top.P1.全能之主第一次角度寄存完毕事件 = true;
            }

            if (ev.ActionId == REST_FLAME)
            {
                float diff = ev.SourceRotation.GetDiffRad(_top.P1.全能之主第一次角度寄存);
                sa.DebugMsg($"计算当前角度{ev.SourceRotation.RadToDeg()} 与 前一次的差为 {diff.RadToDeg()}");
                if (MathF.Abs(diff) > float.Pi / 2) return;
                _top.P1.全能之主为顺时针 = diff < 0;
                _top.P1.全能之主顺逆时针判断完毕 = true;
                sa.DebugMsg($"全能之主方向判断完毕，{(diff < 0 ? "顺" : "逆")}时针");
                _top.P1.全能之主顺逆时针判断完毕事件 = true;
            }
        }
    }

    [ScriptMethod(name: "P1B_全能之主_起跑线", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31501)$"], userControl: true)]
    public async void P1B_全能之主_起跑线(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        if (_top.P1.全能之主起跑线绘制完毕) return;
        _top.P1.全能之主起跑线绘制完毕 = true;

        int  myIndex      = sa.GetMyIndex();
        int  myPriority   = _pd.GetRankOfKey(myIndex);   // 升序排列，从0开始，偶数则优先级高，奇数则优先级低
        bool isHighPrior  = myPriority % 2 == 0;

        if (!await WaitUntilConditions([() => _top.P1.全能之主第一次角度寄存完毕事件], timeoutMs: 6000)) return;
        if (_top.当前阶段 != 1.2) return;
        var startRegion = _top.P1.全能之主第一次角度寄存.RadianToRegion(12, 8, isDiagDiv: true);
        startRegion = (startRegion + 3) % 12;     // 某个安全区角度
        sa.DebugMsg($"某个安全区角度是：{startRegion}，我是高优先级：{isHighPrior}，我排第 {myPriority}");
        var isNotMyRegion = startRegion < 6 ^ isHighPrior;
        if (isNotMyRegion)
            startRegion = (startRegion + 6) % 12;
        sa.DebugMsg($"最终决定的安全区角度：{startRegion}");
        var bossObj = sa.GetById(_top.P1.BossId);
        if (bossObj is null) return;
        var bossPos = bossObj.Position;

        var startRad = ((startRegion + 12 - 8) % 12 * 30f).DegToRad();
        // 绘制一条从boss本体出发到tempRad的线
        var dp = sa.DrawLine(bossPos, 0, 0, 6000, $"P1_全能之主_起跑线", startRad, 1f, 20f, sa.Data.DefaultSafeColor, draw: false);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);

        if (!await WaitUntilConditions([() => _top.P1.全能之主顺逆时针判断完毕事件], timeoutMs: 6000)) return;
        if (_top.当前阶段 != 1.2) return;
        var routeRad = startRad + (_top.P1.全能之主为顺时针 ? -float.Pi / 2 : float.Pi / 2);
        // 绘制顺逆时针表示
        for (int i = 0; i < 4; i++)
        {
            var basePoint = bossPos + new Vector3(0, 0, 1);
            var startPoint = basePoint.RotateAndExtend(bossPos, startRad, (i + 1) * 4.5f);
            var dp0 = sa.DrawLine(startPoint, 0, 0, 6000, $"P1_全能之主_起跑指针", routeRad, 1f, 2f, sa.Data.DefaultSafeColor, draw: false);
            sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp0);
        }

        _top.P1.全能之主第一次角度寄存完毕事件 = false;
        _top.P1.全能之主顺逆时针判断完毕事件 = false;
    }

    [ScriptMethod(name: "P1B_全能之主_轮次增加", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31502"], userControl: Debugging, suppress: 500)]
    public void P1B_全能之主_轮次增加(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        sa.Method.RemoveDraw($"P1_全能之主_R{_top.P1.全能之主轮次}.*");
        _top.P1.全能之主轮次++;
        if (_top.P1.全能之主轮次 > 4) return;
        sa.DebugMsg($"现在是 全能之主 第{_top.P1.全能之主轮次}轮");
    }

    [ScriptMethod(name: "P1B_全能之主_出去提示", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(349[567]|3424)$"])]
    public void P1B_全能之主_出去提示(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;

        if (ev.TargetId != sa.Data.Me) return;
        _top.P1.全能之主出去时间Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        return;

        void Action()
        {
            var statusId = ev.StatusId;
            var dur = sa.GetStatusRemainingTime(sa.Data.MyObject, statusId);
            if (dur > 5f) return;
            sa.Method.TextInfo("出去出去", 2000);
            sa.Method.TTS("出去出去");
            sa.Method.UnregistFrameworkUpdateAction(_top.P1.全能之主出去时间Framework);
        }
    }

    [ScriptMethod(name: "P1B_全能之主_回头提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31502", "TargetIndex:1"])]
    public void P1B_全能之主_回头提示(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        if (ev.TargetId != sa.Data.Me) return;
        sa.Method.TextInfo("回头", 2000);
        sa.Method.TTS("回头");
    }

    [ScriptMethod(name: "P1B_全能之主_点名直线", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:0017"])]
    public void P1B_全能之主_点名直线(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        if (sa.Data.MyObject.IsTank()) return;  // 坦克无需关注
        bool isMe = ev.TargetId == sa.Data.Me;
        sa.DrawRect(_top.P1.BossId, ev.TargetId, 0, 5000, $"P1_全能之主_点名直线", 0, 6, 50, (isMe) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P1B_全能之主_后半指路", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:0017"], suppress: 15000)]
    public void P1B_全能之主_后半指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        var bossObj = sa.GetById(_top.P1.BossId);
        if (bossObj is null) return;
        var bossPos = bossObj.Position;

        List<float> rotDeg = [180, 180, -54, 54, -18, 18, -90, 90];
        int myIndex = sa.GetMyIndex();
        var pos = (bossPos + new Vector3(0, 0, 10)).RotateAndExtend(bossPos, rotDeg[myIndex].DegToRad(),
            sa.Data.MyObject.IsTank() ? 2.5f : 0);
        sa.DrawGuidance(pos, 0, 6000, $"P1_全能之主_后半指路", sa.Data.DefaultSafeColor);

        for (int i = 0; i < 8; i++)
        {
            var dp = sa.DrawLine(bossPos, 0, 0, 6000, $"P1_全能之主_指引线", rotDeg[i].DegToRad(), 20f, 20f, sa.Data.DefaultDangerColor, draw: false);
            dp.Color = i switch
            {
                0 or 1 => new Vector4(0.1f, 0.1f, 1, 1),
                2 or 3 => new Vector4(0.1f, 1f, 0.1f, 1),
                _ => new Vector4(1, 0.1f, 0.1f, 1),
            };
            sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp);
        }
    }

    [ScriptMethod(name: "P1B_全能之主_最远顺劈范围", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:0017"], suppress: 15000)]
    public void P1B_全能之主_最远顺劈范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;

        var runId = _runId;
        var bossId = _top.P1.BossId;
        var myIndex = sa.GetMyIndex();
        var isTank = sa.Data.MyObject.IsTank();
        for (var i = 0; i < 2; i++)
        {
            var slot = i;
            sa.DrawFan(bossId, sa.Data.Me, 0, int.MaxValue, $"P1_全能之主后半_顺劈状态{slot}",
                30f.DegToRad(), 0, 20, 0, Vector4.Zero, update: dp =>
                {
                    dp.Color = Vector4.Zero;
                    if (runId != _runId || _top.当前阶段 != 1.2 || sa.GetById(bossId) is not { } boss) return;
                    var party = sa.Data.PartyList;
                    int first = -1, second = -1;
                    float far = -1, next = -1;
                    for (var j = 0; j < party.Count; j++)
                    {
                        if (sa.GetById(party[j]) is not { } member || !member.IsValid()) continue;
                        var distance = Vector3.DistanceSquared(member.Position, boss.Position);
                        if (distance > far)
                        {
                            (second, next) = (first, far);
                            (first, far) = (j, distance);
                        }
                        else if (distance > next) (second, next) = (j, distance);
                    }
                    if (second < 0) return;
                    var inTopTwo = myIndex == first || myIndex == second;
                    var target = slot == 0 ? first : second;
                    if (isTank && (inTopTwo || target < 2)) return;
                    if (!isTank && inTopTwo && target != myIndex) return;
                    var safe = !isTank && !inTopTwo;
                    dp.TargetObject = party[safe ? slot : target];
                    dp.Radian = (safe ? 120f : 30f).DegToRad();
                    dp.Color = safe ? sa.Data.DefaultSafeColor : new Vector4(1f, 0.1f, 0.1f, 2f);
                });
        }
    }

    [ScriptMethod(name: "P1B_全能之主_扩散波动炮计数", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31504"], suppress: 200, userControl: Debugging)]
    public void P1B_全能之主_扩散波动炮计数(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 1.2) return;
        _top.P1.扩散波动炮次数++;

        if (_top.P1.扩散波动炮次数 == 5)
        {
            sa.Method.RemoveDraw($"P1.*");
        }
    }

    #endregion P1B 全能之主

    private class P1StateParams
    {
        public ulong BossId = 0;

        public Dictionary<int, Vector3> 塔字典 = new();
        public int 线塔轮次 = 0;
        public DateTime 塔触发时间 = DateTime.MinValue;
        public volatile bool 每轮塔收集完毕;
        public volatile bool 前一轮绘图清除完毕;
        public int 接线圈已创建;

        public int 全能之主轮次 = 0;
        public bool 全能之主为顺时针 = false;
        public bool 全能之主起跑线绘制完毕 = false;
        public bool 全能之主顺逆时针判断完毕 = false;
        public float 全能之主第一次角度寄存 = -10;
        public volatile bool 全能之主顺逆时针判断完毕事件;
        public volatile bool 全能之主第一次角度寄存完毕事件;
        public string 全能之主出去时间Framework = "";
        public int 扩散波动炮次数 = 0;

        public void Reset(ScriptAccessory sa)
        {
            BossId = 0;
            塔字典 = new Dictionary<int, Vector3>();
            线塔轮次 = 0;
            塔触发时间 = DateTime.MinValue;

            全能之主轮次 = 0;
            全能之主为顺时针 = false;
            全能之主起跑线绘制完毕 = false;
            全能之主顺逆时针判断完毕 = false;
            全能之主第一次角度寄存 = -10;

            sa.Method.UnregistFrameworkUpdateAction(全能之主出去时间Framework);

            全能之主出去时间Framework = "";

            sa.DebugMsg($"P1参数被reset");
        }

    }


    private partial class RuntimeParams
    {
        public readonly P2StateParams P2 = new();
    }

    #region P2 欧米茄防火墙设置

    [ScriptMethod(name: "———————— 《P2 欧米茄防火墙设置》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P2_欧米茄防火墙设置_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P2A_防火墙_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31552"], userControl: Debugging)]
    public void P2A_防火墙_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 2;
        sa.Method.RemoveDraw($"P1.*");
        _top.P1.Reset(sa);
    }

    [ScriptMethod(name: "P2A_防火墙_BossId记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3155[23])$"], userControl: Debugging)]
    public void P2A_防火墙_BossId记录(Event ev, ScriptAccessory sa)
    {
        const uint FIREWALL_MALE = 31552;
        const uint FIREWALL_FEMALE = 31553;

        switch (ev.ActionId)
        {
            case FIREWALL_FEMALE:
                _top.P2.BossIdFemale = ev.SourceId;
                break;
            case FIREWALL_MALE:
                _top.P2.BossIdMale = ev.SourceId;
                break;
            default:
                return;
        }
    }

    [ScriptMethod(name: "*P2A_防火墙_屏蔽无效目标", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31552"], userControl: true)]
    public void P2A_防火墙_屏蔽无效目标(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2) return;

        if (!SpecialMode) return;
        _top.P2.使能防火墙 = true;
        _top.P2.判断防火墙目标Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        const uint MALE_DISABLE = 3499;
        const uint FEMALE_DISABLE = 3500;
        return;

        void Action()
        {
            var myObject = sa.Data.MyObject;
            if (myObject is null) return;

            if (!_top.P2.使能防火墙)
            {
                if (_top.P2.上一次防火墙状态 == 0) return;
                // P2一运期间
                sa.SetTargetable(sa.GetById(_top.P2.BossIdMale), false);
                sa.SetTargetable(sa.GetById(_top.P2.BossIdFemale), false);
                _top.P2.上一次防火墙状态 = 0;
                return;
            }

            const int MALE_UNTARGETABLE = 1;
            const int FEMALE_UNTARGETABLE = 2;
            const int FREELY_TARGETABLE = 3;
            const int UNREACHABLE = 4;

            int currentState = (myObject.HasStatus(MALE_DISABLE), myObject.HasStatus(FEMALE_DISABLE)) switch
            {
                (true, false) => MALE_UNTARGETABLE,
                (false, true) => FEMALE_UNTARGETABLE,
                (false, false) => FREELY_TARGETABLE,
                _ => UNREACHABLE
            };

            if (currentState == _top.P2.上一次防火墙状态 && _top.P2.上一次防火墙状态 != 0) return;

            _top.P2.上一次防火墙状态 = currentState;
            sa.SetTargetable(sa.GetById(_top.P2.BossIdMale), !myObject.HasStatus(MALE_DISABLE));
            sa.SetTargetable(sa.GetById(_top.P2.BossIdFemale), !myObject.HasStatus(FEMALE_DISABLE));
        }
    }

    [ScriptMethod(name: "P2A_防火墙_一运期间暂时关闭", eventType: EventTypeEnum.Targetable,
        eventCondition: ["Targetable:False", "DataId:regex:^(1571[23])$"], userControl: Debugging, suppress: 1000)]
    public void P2A_防火墙_一运期间暂时关闭(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        sa.DebugMsg($"P2A_防火墙_一运期间暂时关闭");
        _top.P2.使能防火墙 = false;
    }

    [ScriptMethod(name: "P2A_防火墙_男女人性别交换", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3151[78])$"], userControl: Debugging, suppress: 1000)]
    public void P2A_防火墙_男女人性别交换(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        sa.DebugMsg($"P2A_防火墙_男女人性别交换");
        (_top.P2.BossIdFemale, _top.P2.BossIdMale) = (_top.P2.BossIdMale, _top.P2.BossIdFemale);
    }

    [ScriptMethod(name: "*P2A_防火墙_一运后再次开启", eventType: EventTypeEnum.Targetable,
        eventCondition: ["Targetable:True", "DataId:regex:^(1571[23])$"], userControl: Debugging)]
    public void P2A_防火墙_一运后再次开启(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.15) return;
        if (!SpecialMode) return;
        lock (_top.P2)
        {
            _top.P2.可选目标数量++;
            sa.DebugMsg($"P2A_防火墙_一运后再次开启：{_top.P2.可选目标数量}");
            if (_top.P2.可选目标数量 < 2) return;
            sa.DebugMsg($"P2A_防火墙_一运后再次开启");
            _top.P2.使能防火墙 = true;
        }
    }

    [ScriptMethod(name: "P2A_防火墙_二运前关闭防火墙判断", eventType: EventTypeEnum.StatusRemove,
        eventCondition: ["StatusID:regex:^(3500|3499)$"], userControl: Debugging, suppress: 1000)]
    public void P2A_防火墙_二运前关闭防火墙判断(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.Method.UnregistFrameworkUpdateAction(_top.P2.判断防火墙目标Framework);
        _top.P2.使能防火墙 = false;
        sa.SetTargetable(sa.GetById(_top.P2.BossIdMale), true);
        sa.SetTargetable(sa.GetById(_top.P2.BossIdFemale), true);
    }

    [ScriptMethod(name: "*P2A_防火墙_无敌设置不可选中", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(671)$"], userControl: true)]
    public void P2_防火墙_无敌设置不可选中(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        if (!SpecialMode) return;
        sa.SetTargetable(sa.GetById(ev.TargetId), false);
    }

    [ScriptMethod(name: "P2A_防火墙_无敌移除", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:regex:^(671)$"], userControl: Debugging)]
    public void P2_防火墙_无敌移除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.SetTargetable(sa.GetById(ev.TargetId), true);
    }

    #endregion P2 欧米茄防火墙设置

    #region P2A 协作程序

    [ScriptMethod(name: "———————— 《P2A 协作程序》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P2A_协作程序_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P2A_协作程序_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31550"], userControl: Debugging)]
    public void P2A_协作程序_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 2.1;
        _pd.Init("P2索尼");
        _pd.AddPriorities([2, 3, 1, 8, 4, 5, 6, 7]);    // 数值越低，代表优先级越高
    }

    [ScriptMethod(name: "P2A_协作程序_远近记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3427|3428)$"], userControl: Debugging, suppress: 10000)]
    public void P2_协作程序_远近记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        const uint MID_GLITCH = 3427, REMOTE_GLITCH = 3428;
        _top.P2.协作程序是远线 = ev.StatusId == REMOTE_GLITCH;
        sa.DebugMsg($"记录下协作程序是 {(_top.P2.协作程序是远线 ? "远" : "近")} 线");
    }

    [ScriptMethod(name: "P2A_协作程序_索尼记录", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(01A[0123])$"], userControl: Debugging)]
    public void P2_协作程序_索尼记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        const uint CIRCLE_1 = 416, CROSS_2 = 419, TRIANGLE_3 = 417, SQUARE_4 = 418;
        lock (_pd)
        {
            var idx = sa.GetPlayerIdIndex((uint)ev.TargetId);
            var priVal = ev.Id0() switch
            {
                CIRCLE_1 => 10,
                CROSS_2 => 20,
                TRIANGLE_3 => 30,
                SQUARE_4 => 40,
                _ => 0
            };
            _pd.AddPriority(idx, priVal);
            _pd.AddActionCount();
            if (_pd.ActionCount != 8) return;

            // 为排在右边的四个人加上100优先值
            var (key1, key2, key3, key4) = (_pd.GetEntryAtRank(1).Key,
                _pd.GetEntryAtRank(3).Key,
                _pd.GetEntryAtRank(5).Key, _pd.GetEntryAtRank(7).Key);

            _pd.AddPriority(key1, 100);
            _pd.AddPriority(key2, 100);
            _pd.AddPriority(key3, 100);
            _pd.AddPriority(key4, 100);
        }

    }

    [ScriptMethod(name: "P2A_协作程序_男女人攻击范围", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:7747", "SourceDataId:regex:^(1571[45])$"])]
    public void P2_协作程序_男女人攻击范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        Vector3 pos = ev.SourcePosition;
        if (Vector3.Distance(pos, Center) > 12) return;

        var obj = sa.GetById(ev.SourceId);
        if (obj == null) return;

        var dataId = obj.DataId;
        var transId = sa.GetTransformationId(obj);
        if (transId == null) return;

        const uint MAN = 15714, WOMAN = 15715;
        // const byte MAN_CHARIOT = 0, MAN_DONUT = 4, WOMAN_CROSS = 0, WOMAN_HOTWING = 4;

        switch (dataId == MAN, transId == 0)
        {
            case (true, true):
                sa.DrawCircle(ev.SourceId, 0, 5500, $"P2_协作程序_男女人攻击范围_男钢铁", 10, sa.Data.DefaultDangerColor);
                break;
            case (true, false):
                sa.DrawDonut(ev.SourceId, 0, 5500, $"P2_协作程序_男女人攻击范围_男月环", 40, 10, sa.Data.DefaultDangerColor);
                break;
            case (false, true):
                var dp1 = sa.DrawRect(ev.SourceId, 0, 5500, $"P2_协作程序_男女人攻击范围_女十字1", 0, 10, 60, sa.Data.DefaultDangerColor, draw: false);
                var dp2 = sa.DrawRect(ev.SourceId, 0, 5500, $"P2_协作程序_男女人攻击范围_女十字2", float.Pi / 2, 10, 60, sa.Data.DefaultDangerColor, draw: false);
                sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp1);
                sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp2);
                break;
            case (false, false):
                var dp3 = sa.DrawDonut(ev.SourceId, 0, 5500, $"P2_协作程序_男女人攻击范围_女辣翅", 60, 8, sa.Data.DefaultDangerColor, draw: false);
                sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.HotWing, dp3);
                break;
        }
    }

    [ScriptMethod(name: "P2A_协作程序_男女人攻击范围删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3152[56])$"], userControl: Debugging, suppress: 10000)]
    public void P2_协作程序_男女人攻击范围删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        // 采用男人的钢铁月环释放标记删除
        sa.Method.RemoveDraw($"P2_协作程序_男女人攻击范围.*");
        _top.P2.眼睛激光准备绘图 = true;
    }

    [ScriptMethod(name: "P2A_协作程序_眼睛激光范围", eventType: EventTypeEnum.EnvControl, eventCondition: ["Flag:2"])]
    public async void P2_协作程序_眼睛激光范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        if (!await WaitUntilConditions([() => _top.P2.眼睛激光准备绘图], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 2.1) return;
        var basePos = new Vector3(100, 0, 80);
        var eyePos = basePos.RotateAndExtend(Center, -45f.DegToRad() * _top.P2.大眼睛方位);
        sa.DrawRect(eyePos, Center, 0, 10000, "P2_协作程序_眼睛激光", 0, 16, 40, sa.Data.DefaultDangerColor);
        _top.P2.眼睛激光准备绘图 = false;
    }

    [ScriptMethod(name: "P2A_协作程序_眼睛激光与索尼指路删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31521"], userControl: Debugging)]
    public void P2_协作程序_眼睛激光与索尼指路删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        sa.Method.RemoveDraw($"P2_协作程序_眼睛激光");
        sa.Method.RemoveDraw($"P2_协作程序_索尼站位");
    }

    [ScriptMethod(name: "P2A_协作程序_眼睛激光方位记录",
        eventType: EventTypeEnum.EnvControl,
        eventCondition: ["Flag:2"], userControl: Debugging)]
    public void P2_协作程序_眼睛激光方位记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        var region = ev.Index() - 1;
        sa.DebugMsg($"记录下Flag2，region：{region}");
        // Index从1开始，以A为初始，顺时针增加
        _top.P2.大眼睛方位 = (int)region;
        _top.P2.眼睛激光方位记录 = true;
    }

    [ScriptMethod(name: "P2A_协作程序_索尼站位", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3152[56])$"],
        userControl: true, suppress: 10000)]
    public async void P2_协作程序_索尼站位(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        if (!await WaitUntilConditions([() => _top.P2.眼睛激光方位记录])) return;

        // BasePos的定义均以 圆高-叉高-角高-方高-圆低-...的顺序
        List<Vector3> middleBasePos =
        [
            new(88.5f, 0, 85.5f), new(88.5f, 0, 95.0f), new(88.5f, 0, 105.0f), new(88.5f, 0, 114.5f),
            new(111.5f, 0, 85.5f), new(111.5f, 0, 95.5f), new(111.5f, 0, 105.0f), new(111.5f, 0, 114.5f)
        ];
        List<Vector3> farBasePos =
        [
            new(91.5f, 0, 83.0f), new(82.0f, 0, 93.0f), new(82.0f, 0, 107.0f), new(91.5f, 0, 117.0f),
            new(108.5f, 0, 117.0f), new(118.0f, 0, 107.0f), new(118.0f, 0, 93.0f), new(108.5f, 0, 83.0f)
        ];

        sa.DebugMsg(_pd.ShowPriorities());
        var rank = _pd.GetRankOfKey(sa.GetMyIndex());
        var pos = (_top.P2.协作程序是远线 ? farBasePos : middleBasePos)[rank].RotateAndExtend(Center, _top.P2.大眼睛方位 * -45f.DegToRad());
        sa.DrawGuidance(pos, 0, 10000, $"P2_协作程序_索尼站位", sa.Data.DefaultSafeColor);

        _top.P2.眼睛激光方位记录 = false;
    }

    [ScriptMethod(name: "P2A_协作程序_男人钢铁位置记录", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31516"], userControl: Debugging)]
    public void P2_协作程序_男人钢铁位置记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        _top.P2.男人钢铁方位 = ev.SourcePosition.GetRadian(Center).RadianToRegion(8, isDiagDiv: true);
        sa.DebugMsg($"男人钢铁方位 {_top.P2.男人钢铁方位}");
        _top.P2.男人钢铁方位记录 = true;
    }

    [ScriptMethod(name: "P2A_协作程序_分摊记录", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:0064"], userControl: Debugging)]
    public void P2_协作程序_分摊站位(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.1) return;
        lock (_pd)
        {
            var index = sa.GetPlayerIdIndex((uint)ev.TargetId);
            _pd.AddPriority(index, 1000);

            // 找到连线搭档，增加优先值
            var icon = _pd[index].GetDecimalDigit(1);
            foreach (var kvp in _pd.Entries.Values)
            {
                if (kvp.Key == index) continue;
                if (kvp.Value.GetDecimalDigit(1) != icon) continue;
                _pd.AddPriority(kvp.Key, 500);
            }

            _pd.AddActionCount();
            if (_pd.ActionCount < 10) return;
            _top.P2.分摊记录 = true;
            sa.DebugMsg(_pd.ShowPriorities());
            _top.当前阶段 = 2.15;
            sa.DebugMsg($"阶段转为{_top.当前阶段}");
        }
    }

    [ScriptMethod(name: "P2A_协作程序_分摊指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31521"], userControl: true)]
    public async void P2_协作程序_分摊指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 is not (2.1 or 2.15)) return;
        var p2 = _top.P2;

        if (!await WaitUntilConditions([
            () => p2.分摊记录,
            () => p2.男人钢铁方位记录
        ])) return;

        try
        {
            int leftRegion = (p2.男人钢铁方位 + 2 + 8) % 8;
            int rightRegion = (p2.男人钢铁方位 - (p2.协作程序是远线 ? 2 : 4) + 8) % 8;
            sa.DebugMsg($"分摊左方位 {leftRegion}，右方位 {rightRegion}");

            var dp1 = sa.DrawLine(Center, 0, 0, 6000, $"P2_协作程序_指引线左", leftRegion * 45f.DegToRad(), 20f, 20f, sa.Data.DefaultDangerColor,
                draw: false);
            dp1.Color = new Vector4(0.1f, 1f, 0.1f, 1);
            var dp2 = sa.DrawLine(Center, 0, 0, 6000, $"P2_协作程序_指引线右", rightRegion * 45f.DegToRad(), 20f, 20f, sa.Data.DefaultDangerColor,
                draw: false);
            dp2.Color = new Vector4(0.1f, 1f, 0.1f, 1);
            sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp1);
            sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp2);

            // 左：男人钢铁方位记录+2；右：-2（远）或-4（中）
            const int IDLE = 1;
            const int STACK_PARTNER = 2;
            const int STACK_SOURCE = 3;

            int myPriVal = _pd[sa.GetMyIndex()];
            int myRank = _pd.GetRankOfKey(sa.GetMyIndex());

            (int myState, string myStateStr) = myPriVal switch
            {
                > 1000 => (STACK_SOURCE, "分摊源"),
                > 500 => (STACK_PARTNER, "分摊搭档"),
                _ => (IDLE, "闲人")
            };

            int safePosRegion = 0;
            bool bothStackSourceAtRight = _pd.GetEntryAtRank(1, true).Value.GetDecimalDigit(2) == 1;
            bool bothStackSourceAtLeft = _pd.GetEntryAtRank(0, true).Value.GetDecimalDigit(2) == 0;

            switch (myState)
            {
                case IDLE:
                {
                    safePosRegion = myPriVal.GetDecimalDigit(2) == 0 ? leftRegion : rightRegion;
                    // safePosRegion = myRank <= 1 ? leftRegion : rightRegion;
                    break;
                }
                case STACK_PARTNER:
                {
                    var needReverse = bothStackSourceAtLeft || (bothStackSourceAtRight && p2.协作程序是远线);
                    safePosRegion = myRank == (needReverse ? 5 : 4) ? leftRegion : rightRegion;
                    break;
                }
                case STACK_SOURCE:
                {
                    var needReverse = bothStackSourceAtRight && !p2.协作程序是远线;
                    safePosRegion = myRank == (needReverse ? 7 : 6) ? leftRegion : rightRegion;
                    break;
                }
            }
            sa.DebugMsg($"玩家类型为 {myStateStr}，安全区在 {(safePosRegion == leftRegion ? "左" : "右")}");
            var pos = new Vector3(100, 0, 105).RotateAndExtend(Center, safePosRegion * 45f.DegToRad());
            sa.DrawGuidance(pos, 0, 10000, $"P2_协作程序_分摊击退位置", sa.Data.DefaultSafeColor);

            if (!await WaitUntilConditions([() => p2.女人击退记录], timeoutMs: 10000)) return;
            if (_top.当前阶段 is not (2.1 or 2.15)) return;

            sa.Method.RemoveDraw($"P2_协作程序_分摊击退位置");
            var pos2 = new Vector3(100, 0, p2.协作程序是远线 ? 119.5f : 115f).RotateAndExtend(Center, safePosRegion * 45f.DegToRad());
            sa.DrawGuidance(pos2, 0, 10000, $"P2_协作程序_分摊击退后续", sa.Data.DefaultSafeColor);

            if (!await WaitUntilConditions([() => p2.男人分摊钢铁记录], timeoutMs: 10000)) return;
            if (_top.当前阶段 is not (2.1 or 2.15)) return;
            sa.Method.RemoveDraw($"P2_协作程序.*");
        }
        finally
        {
            p2.分摊记录 = false;
            p2.男人钢铁方位记录 = false;
            p2.女人击退记录 = false;
            p2.男人分摊钢铁记录 = false;
        }
    }

    [ScriptMethod(name: "P2A_协作程序_女人场中击退记录", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31534"],
        userControl: Debugging, suppress: 10000)]
    public void P2_协作程序_女人击退记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.15) return;
        _top.P2.女人击退记录 = true;
    }

    [ScriptMethod(name: "P2A_协作程序_男人分摊钢铁记录", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31526"],
        userControl: Debugging, suppress: 10000)]
    public void P2_协作程序_男人分摊钢铁记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.15) return;
        _top.P2.男人分摊钢铁记录 = true;
    }

    #endregion P2A 协作程序

    #region P2B 刀光剑舞

    [ScriptMethod(name: "———————— 《P2B 刀光剑舞》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P2B_刀光剑舞_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P2B_刀光剑舞_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31544"], userControl: Debugging)]
    public void P2_刀光剑舞_分P(Event @event, ScriptAccessory accessory)
    {
        _top.当前阶段 = 2.2;
    }

    [ScriptMethod(name: "P2B_刀光剑舞_射手天箭", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31539"], userControl: true)]
    public void P2_刀光剑舞_射手天剑(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.DrawRect(ev.SourceId, 1000, 7000, $"P2_刀光剑舞_射手天剑", 0, 10, 42, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P2B_刀光剑舞_射手天箭删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31539"], userControl: Debugging)]
    public void P2_刀光剑舞_射手天箭删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.Method.RemoveDraw($"P2_刀光剑舞_射手天箭");
    }

    [ScriptMethod(name: "P2B_刀光剑舞_接线顺劈", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3154[01])$"], userControl: true)]
    public void P2_刀光剑舞_接线顺劈(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        var dp = sa.DrawFan(ev.SourceId, 0, 5500, 2000, $"P2_刀光剑舞_接线顺劈",
            float.Pi / 2, 0, 40, 0, sa.Data.DefaultDangerColor, draw: false);
        dp.TargetResolvePattern = PositionResolvePatternEnum.TetherTarget;
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Fan, dp);
    }

    [ScriptMethod(name: "P2B_刀光剑舞_接线顺劈删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3154[01])$"], userControl: Debugging, suppress: 10000)]
    public void P2_刀光剑舞_接线顺劈删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.Method.RemoveDraw($"P2_刀光剑舞_接线顺劈");
    }

    [ScriptMethod(name: "P2B_刀光剑舞_盾连击指路方向提示", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31527"], userControl: true)]
    public void P2_刀光剑舞_盾连击指路方向提示(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        if (sa.Data.MyObject.IsTank())
        {
            var dp = sa.DrawLine(sa.Data.Me, ev.SourceId, 0, 10000, $"P2_刀光剑舞_盾连击男人连线", 0, 3f, 10f, sa.Data.DefaultSafeColor, byY: true, draw: false);
            dp.Color = new Vector4(0f, 1f, 1f, 1f);
            sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp);

            var spos = ev.SourcePosition;
            var myPos = new Vector3(100, 0, 108).RotateAndExtend(Center,
                spos.GetRadian(Center) + (sa.GetMyIndex() == 0 ? 20f : -20f).DegToRad());
            sa.DrawGuidance(myPos, 0, 10000, $"P2_刀光剑舞_盾连击指路方向提示", sa.Data.DefaultSafeColor);
        }
        else
            sa.DrawGuidance(Center, 0, 10000, $"P2_刀光剑舞_盾连击指路方向提示", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P2B_刀光剑舞_盾连击指路方向删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31527"], userControl: Debugging)]
    public void P2_刀光剑舞_盾连击指路方向删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.Method.RemoveDraw($"P2_刀光剑舞_盾连击.*");
    }

    [ScriptMethod(name: "P2B_刀光剑舞_盾连击后分摊", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31528", "TargetIndex:1"], userControl: true)]
    public void P2_刀光剑舞_盾连击后分摊(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;

        var targetIsMe = ev.TargetId == sa.Data.Me;
        var dp = sa.DrawCircle(ev.SourceId, 0, 10000, $"P2_刀光剑舞_分摊", 6f, (!targetIsMe) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
        dp.SetDistanceOrder(true, true, 1);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Circle, dp);

        sa.Method.TextInfo(targetIsMe ? "出去出去" : "集合分摊", 3000);
        sa.Method.TTS(targetIsMe ? "出去出去" : "集合分摊");
    }

    [ScriptMethod(name: "P2B_刀光剑舞_盾连击后分摊删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31529", "TargetIndex:1"], userControl: Debugging)]
    public void P2_刀光剑舞_盾连击后分摊删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.2) return;
        sa.Method.RemoveDraw($"P2_刀光剑舞_分摊");
    }

    #endregion P2B 刀光剑舞

    #region P2C 转场

    [ScriptMethod(name: "P2C_转场_分P", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31507"], userControl: Debugging)]
    public void P2C_转场_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 2.5;
        _pd.Init("P2.5转场");
    }

    [ScriptMethod(name: "P2C_转场_记录头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1234679]|10)$"],
        userControl: Debugging)]
    public void P2C_转场_记录头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Transition)) return;
            RecordTransition(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordTransition(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击1234、锁链12、禁止12
        if (_top.当前阶段 != 2.5) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x06 => 100,   // 锁链1
                0x07 => 110,   // 锁链2
                0x09 => 200,   // 禁止1
                0x10 => 210,   // 禁止2
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P2C_转场_记录头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P2.转场头标记录 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P2C_转场_初始位置指路", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3426)$"],
        userControl: true, suppress: 10000)]
    public async void P2C_转场_初始位置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;
        var runId = _runId;

        // Atk1-4, Bind1-2, Stop1-2
        List<float> deg = [-90f, -30f, 30f, 90f, -150f, 150f, -150f, 150f];
        int myIndex = sa.GetMyIndex();

        var hasMarker = await WaitUntilConditions([() => _top.P2.转场头标记录], timeoutMs: 3000);
        if (runId != _runId || _top.当前阶段 != 2.5) return;

        if (!hasMarker)
        {
            sa.DebugMsg($"未在一定时间内检测到头标，启用THD优先级排列");
            _pd.AddPriorities([1, 2, 3, 4, 5, 6, 7, 8]);
            for (int i = 0; i < sa.Data.PartyList.Count; i++)
            {
                var obj = sa.GetById(sa.Data.PartyList[i]);
                if (obj is null) return;
                (bool hasStack, bool hasSpread) = (((IBattleChara)obj).HasStatus(3426), ((IBattleChara)obj).HasStatus(3425));
                var priVal = (hasStack, hasSpread) switch
                {
                    (true, false) => 100,
                    (false, true) => 10,
                    (false, false) => 200,
                    _ => 0
                };
                if (priVal == 0) return;
                _pd.AddPriority(i, priVal);
            }
        }

        float myPosDeg = deg[_pd.GetRankOfKey(myIndex)];
        var pos = new Vector3(100, 0, 119.5f).RotateAndExtend(Center, myPosDeg.DegToRad());
        sa.DrawGuidance(pos, 0, 5000, $"P2C_转场_初始位置指路", sa.Data.DefaultSafeColor);
        _top.P2.转场头标记录 = false;
    }

    [ScriptMethod(name: "P2C_转场_地震", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3156[789]|31570)$", "TargetIndex:1"],
        userControl: true)]
    public void P2C_转场_地震(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;
        const uint CHARIOT = 31567, DONUT_1 = 31568, DONUT_2 = 31569, DONUT_3 = 31570;

        (int outScale, int innerScale, int donutCount) = ev.ActionId switch
        {
            CHARIOT => (12, 6, 1),
            DONUT_1 => (18, 12, 2),
            DONUT_2 => (24, 18, 3),
            _ => (0, 0, 4)
        };

        string prefix = "P2C_转场_地震月环";
        sa.Method.RemoveDraw($"{prefix}{donutCount-1}");
        if (donutCount == 4) return;

        var dp = sa.DrawDonut(Center, 0, 10000, $"{prefix}{donutCount}", outScale, innerScale, sa.Data.DefaultDangerColor, draw: false);
        dp.Color = sa.Data.DefaultDangerColor.WithW(2f);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp);

        if (donutCount != 3) return;
        sa.Method.RemoveDraw($"P2C_转场_初始位置指路");
    }

    [ScriptMethod(name: "P2C_转场_手臂位置记录", eventType: EventTypeEnum.PlayActionTimeline,
        eventCondition: ["Id:regex:^(774[78])$", "SourceDataId:regex:^(1571[89])$"], userControl: Debugging, suppress: 10000)]
    public void P2C_转场_手臂位置记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;
        var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(6, isDiagDiv: true);
        _top.P2.转场手臂先正三角 = region % 2 == 1;
    }

    [ScriptMethod(name: "P2C_转场_分摊分散指路", eventType: EventTypeEnum.StartCasting,
        eventCondition: ["ActionId:regex:^(31566)$"], userControl: true, suppress: 10000)]
    public void P2C_转场_分摊分散指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;

        // Atk1-4, Bind1-2, Stop1-2
        List<float> deg = [-90f, -30f, 30f, 90f, -150f, 150f, -150f, 150f];
        int myPriIndex = _pd.GetRankOfKey(sa.GetMyIndex());

        float myPosDeg = deg[myPriIndex];
        Vector3 regionPos = new Vector3(100, 0, 119.5f).RotateAndExtend(Center, myPosDeg.DegToRad());

        List<bool> ccwPrep     = [false, true, false, true, true, false, true, false];
        List<bool> ccwMovement = [true, false, true, false, false, true, false, true];

        const float PREP_ROTATE_DEG_BASE = 7.5f;
        const float MOVEMENT_ROTATE_DEG_BASE = 25f;
        const float MOVEMENT_EXTEND_DISTANCE_BASE = -3f;

        float prepRotateDeg = PREP_ROTATE_DEG_BASE.DegToRad() * (ccwPrep[myPriIndex] ? 1 : -1) * (_top.P2.转场手臂先正三角 ? 1 : -1);
        float movementRotateDeg = MOVEMENT_ROTATE_DEG_BASE.DegToRad() * (ccwMovement[myPriIndex] ? 1 : -1) * (_top.P2.转场手臂先正三角 ? 1 : -1);

        Vector3 prepPos = regionPos.RotateAndExtend(Center, prepRotateDeg);
        Vector3 movementPos = prepPos.RotateAndExtend(Center, movementRotateDeg, MOVEMENT_EXTEND_DISTANCE_BASE);

        sa.DrawGuidance(prepPos, 0, 2000, $"P2C_转场_分摊分散指路1", sa.Data.DefaultSafeColor);
        sa.DrawGuidance(prepPos, movementPos, 0, 2000, $"P2C_转场_分摊分散指路2预备", sa.Data.DefaultDangerColor);
        sa.DrawGuidance(movementPos, 2000, 2000, $"P2C_转场_分摊分散指路2", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "*P2C_转场_屏蔽场地月环与手臂钢铁释放后特效", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3156[689]|31570)$", "TargetIndex:1"], userControl: true)]
    public void P2C_转场_屏蔽特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById((uint)ev.SourceId), false);
    }

    #endregion P2C 转场

    private class P2StateParams
    {
        public ulong BossIdMale = 0;
        public ulong BossIdFemale = 0;

        public int 上一次防火墙状态 = 0;
        public bool 协作程序是远线 = false;
        public int 可选目标数量 = 0;
        public bool 使能防火墙 = false;
        public bool 转场手臂先正三角 = false;
        public int 大眼睛方位 = 0;
        public int 男人钢铁方位 = 0;

        public volatile bool 眼睛激光方位记录;
        public volatile bool 分摊记录;
        public volatile bool 男人钢铁方位记录;
        public volatile bool 女人击退记录;
        public volatile bool 男人分摊钢铁记录;
        public volatile bool 眼睛激光准备绘图;
        public volatile bool 转场头标记录;

        public string 判断防火墙目标Framework = "";

        public void Reset(ScriptAccessory sa)
        {
            BossIdMale = 0;
            BossIdFemale = 0;

            上一次防火墙状态 = 0;
            协作程序是远线 = false;
            可选目标数量 = 0;
            使能防火墙 = false;
            转场手臂先正三角 = false;
            大眼睛方位 = 0;
            男人钢铁方位 = 0;

            sa.Method.UnregistFrameworkUpdateAction(判断防火墙目标Framework);
            判断防火墙目标Framework = "";
        }

    }


    private partial class RuntimeParams
    {
        public readonly P3StateParams P3 = new();
    }

    #region P3A 你好世界

    [ScriptMethod(name: "———————— 《P3A 你好世界》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P3A_你好世界_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "*P3_欧米茄_透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31573"], userControl: true)]
    public void P3_欧米茄_透明化(Event ev, ScriptAccessory sa)
    {
        if (!SpecialMode) return;
        if (sa.GetById(ev.SourceId) is not { } obj) return;
        if (obj.DataId != 15717) return;
        sa.AlphaModify(obj, 0.5f);
    }

    [ScriptMethod(name: "P3A_你好世界_初始八方", eventType: EventTypeEnum.Targetable, eventCondition: ["DataId:15717"], userControl: true)]
    public void P3A_你好世界_初始八方(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 2.5) return;
        List<int> region = [4, 2, 6, 0, 7, 1, 5, 3];
        sa.DrawGuidance(new Vector3(100, 0, 105f).RotateAndExtend(Center, region[sa.GetMyIndex()] * 45f.DegToRad()), 0,
            5000, $"P3A_你好世界_初始八方", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P3A_你好世界_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31573"], userControl: Debugging)]
    public void P3A_你好世界_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 3;
        _top.P2.Reset(sa);
        _pd.Init("P3HW");
        _top.P3.BossId = ev.SourceId;

        ResetSupportUnitVisibility(sa);
    }

    [ScriptMethod(name: "P3A_你好世界_初始八方删除", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31573"], userControl: Debugging)]
    public void P3A_你好世界_初始八方删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        sa.Method.RemoveDraw($"P3A_你好世界_初始八方");
    }

    [ScriptMethod(name: "P3A_你好世界_Buff记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(343[6789]|3527)$"],
        userControl: Debugging)]
    public void P3A_你好世界_Buff记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        if (ev.SourceId == 0x00000000) return;
        const uint STACK_PREP = 3436;
        const uint DEFAMATION_PREP = 3437;
        const uint RED_ROT_PREP = 3438;
        const uint BLUE_ROT_PREP = 3439;
        const uint NEED_DEFAMATION = 3527;

        lock (_pd)
        {
            if (_pd.ActionCount >= 10) return;
            var score = ev.StatusId switch
            {
                BLUE_ROT_PREP   => 2,
                RED_ROT_PREP    => 4,
                STACK_PREP      => 1,
                DEFAMATION_PREP => 16,
                NEED_DEFAMATION => 8,
                _ => 0
            };
            _pd.AddPriority(sa.GetPlayerIdIndex((uint)ev.TargetId), score);
            _pd.AddActionCount();
            if (_pd.GetEntryAtRank(0, true).Value != 20) return;
            _top.P3.大圈是红塔 = true;

        }
    }

    [ScriptMethod(name: "P3A_你好世界_轮数增加", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31599)$"],
        userControl: Debugging)]
    public void P3A_你好世界_轮数增加(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        _top.P3.你好世界轮数++;
        _top.P3.红塔位置 = 0;
        _top.P3.蓝塔位置 = 0;
        sa.DebugMsg($"现在是 你好世界 第{_top.P3.你好世界轮数}轮");
        sa.DebugMsg(_pd.ShowPriorities());
        _top.P3.你好世界轮数记录 = true;
    }

    [ScriptMethod(name: "P3A_你好世界_红蓝塔方位记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3158[34])$"],
        userControl: Debugging)]
    public async void P3A_你好世界_红蓝塔方位记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;

        if (!await WaitUntilConditions([() => _top.P3.你好世界轮数记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3) return;

        const uint RED_TOWER = 31583;
        const uint BLUE_TOWER = 31584;

        lock (_pd)
        {
            var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(8, isDiagDiv: true);
            if (ev.ActionId == RED_TOWER)
                AddTowerParam(ref _top.P3.红塔位置, region);
            else
                AddTowerParam(ref _top.P3.蓝塔位置, region);
            if (_top.P3.红塔位置 / 100 + _top.P3.蓝塔位置 / 100 < 4) return;
            _top.P3.红蓝塔方位记录 = true;
        }
        void AddTowerParam(ref int towerParam, int region)
        {
            towerParam += region * (towerParam > 0 ? 1 : 10);
            towerParam += 100;
        }
    }

    [ScriptMethod(name: "P3A_你好世界_初始目的地标注", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31599)$"],
        userControl: true)]
    public async void P3A_你好世界_初始目的地标注(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;

        //  分摊后拉远 -> 分摊 -> 大圈后靠近 -> 大圈 ->
        const int STATE_REMOTE_BREAK = 0;
        const int STATE_STACK = 1;
        const int STATE_LOCAL_BREAK = 2;
        const int STATE_DEFAMATION = 3;

        if (!await WaitUntilConditions([
            () => _top.P3.你好世界轮数记录,
            () => _top.P3.红蓝塔方位记录
        ], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3) return;

        const float REMOTE_OUT = 11.5f;
        const float STACK_OUT = 12f;
        const float DEFAMATION_OUT = 15f;
        const float LOCAL_OUT = 14f;

        const float REMOTE_CLOSE_DEG = 30f;
        const float STACK_CLOSE_DEG = 20f;
        const float DEFAMATION_CLOSE_DEG = 0f;
        const float LOCAL_CLOSE_DEG = -30f;

        try
        {
            // 计算玩家当前状态（0:远线, 1:分摊, 2:近线, 3:大圈）
            var myState = (_pd.GetRankOfKey(sa.GetMyIndex()) / 2 + _top.P3.你好世界轮数 - 1 + 4) % 4;
            sa.DebugMsg($"玩家当前状态：{myState}，0分摊远线，1分摊塔，2大圈近线，3大圈塔");
            sa.DebugMsg($"红塔位置：{_top.P3.红塔位置}，蓝塔位置：{_top.P3.蓝塔位置}，大圈是红塔 {_top.P3.大圈是红塔}");

            int defamationTower = _top.P3.大圈是红塔 ? _top.P3.红塔位置 : _top.P3.蓝塔位置;
            int stackTower = _top.P3.大圈是红塔 ? _top.P3.蓝塔位置 : _top.P3.红塔位置;
            var (towerPos, baseAngle, extend, prefix) = GetStateConfig(myState, defamationTower, stackTower);
            DrawDestinationMarks(sa, towerPos, baseAngle, extend, prefix, _top.P3.你好世界轮数);
            sa.Method.TextInfo(prefix, 5000);
        }
        finally
        {
            _top.P3.红蓝塔方位记录 = false;
        }

        return;

        (int towerPos, float baseAngle, float extend, string prefix) GetStateConfig(
            int state, int defamationTower, int stackTower)
        {
            return state switch
            {
                STATE_DEFAMATION   => (defamationTower, DEFAMATION_CLOSE_DEG, DEFAMATION_OUT, $"大圈【{(_top.P3.大圈是红塔 ? "红" : "蓝")}】塔内"),
                STATE_REMOTE_BREAK => (stackTower,      REMOTE_CLOSE_DEG,     REMOTE_OUT,     $"远线【{(_top.P3.大圈是红塔 ? "蓝" : "红")}】塔间分摊"),
                STATE_STACK        => (stackTower,      STACK_CLOSE_DEG,      STACK_OUT,      $"分摊【{(_top.P3.大圈是红塔 ? "蓝" : "红")}】塔内"),
                STATE_LOCAL_BREAK  => _top.P3.你好世界轮数 == 4
                                    ? (stackTower,      REMOTE_CLOSE_DEG,     REMOTE_OUT,     $"近线第四轮【{(_top.P3.大圈是红塔 ? "蓝" : "红")}】塔间分摊") // 第4轮的近线使用远线
                                    : (defamationTower, LOCAL_CLOSE_DEG,      LOCAL_OUT,      $"近线【{(_top.P3.大圈是红塔 ? "红" : "蓝")}】塔外分散"), // 其他轮次使用大圈塔
                _ => throw new ArgumentException($"未知状态: {state}")
            };
        }

        void DrawDestinationMarks(ScriptAccessory sa, int towerPos, float baseAngle,
            float extend, string prefix, int round)
        {
            // 判断第一个塔是否记录在个位（true:个位, false:十位）
            // bool isFirstAtDigitOne = towerPos.GetDecimalDigit(1) < towerPos.GetDecimalDigit(2);
            // 两者之差为±2或±6，当相减结果为-2或6时，个位数代表的塔方位为第一枚，逆时针转动2后为第二枚
            bool isFirstAtDigitOne = Math.Abs(2 - (towerPos.GetDecimalDigit(1) - towerPos.GetDecimalDigit(0))) == 4;
            float direction = isFirstAtDigitOne ? 1f : -1f;

            for (int i = 1; i <= 2; i++)
            {
                float offsetAngle = baseAngle * direction * (i == 1 ? 1f : -1f);
                int region = towerPos.GetDecimalDigit(2 - i);

                Vector3 basePos = new Vector3(100, 0, 100 + extend);
                float rotateRad = (region * 45f + offsetAngle).DegToRad();
                Vector3 pos = basePos.RotateAndExtend(Center, rotateRad);

                sa.DebugMsg($"绘制 第{round}轮 {prefix}");
                var dp = sa.DrawCircle(pos, 0, 10000, $"P3A_你好世界_初始目的地标注_R{round}_{prefix}{i}", 0.5f, sa.Data.DefaultSafeColor, draw: false);
                dp.Color = sa.Data.DefaultSafeColor.WithW(2f);
                sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Circle, dp);
            }
        }
    }

    [ScriptMethod(name: "P3A_你好世界_大圈与近线传毒标注", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3158[34])$", "TargetIndex:1"],
        userControl: true, suppress: 500)]
    public void P3A_你好世界_大圈与近线传毒标注(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;

        //  分摊后拉远 -> 分摊 -> 大圈后靠近 -> 大圈 ->
        const int STATE_REMOTE_BREAK = 0;
        const int STATE_STACK = 1;
        const int STATE_LOCAL_BREAK = 2;
        const int STATE_DEFAMATION = 3;

        // 计算玩家当前状态（0:远线, 1:分摊, 2:近线, 3:大圈）
        var myState = (_pd.GetRankOfKey(sa.GetMyIndex()) / 2 + _top.P3.你好世界轮数 - 1 + 4) % 4;
        var myPos = sa.Data.MyObject.Position;

        // 大圈标注八方点
        if (myState == STATE_DEFAMATION)
        {
            var targetPos = GetDefamationPosition();
            sa.DrawGuidance(targetPos, 0, 5000, $"P3A_你好世界_大圈标注_R{_top.P3.你好世界轮数}_{myState}", sa.Data.DefaultSafeColor);
            return;
        }

        // 近线标注大圈传毒
        if (myState == STATE_LOCAL_BREAK)
        {
            if (_top.P3.你好世界轮数 == 4) return;
            var target = GetDefamationPlayer(sa);
            sa.DrawGuidance(target, 0, 5000, $"P3A_你好世界_近线标注_R{_top.P3.你好世界轮数}_{myState}", sa.Data.DefaultSafeColor);
        }

        // 本地方法：获取大圈应去的塔位置
        Vector3 GetDefamationPosition()
        {
            var towerRegion = _top.P3.大圈是红塔 ? _top.P3.红塔位置 : _top.P3.蓝塔位置;
            var towerRegion1 = towerRegion.GetDecimalDigit(1);
            var towerRegion2 = towerRegion.GetDecimalDigit(0);

            var pos1 = new Vector3(100, 0, 114).RotateAndExtend(Center, towerRegion1 * 45f.DegToRad());
            var pos2 = new Vector3(100, 0, 114).RotateAndExtend(Center, towerRegion2 * 45f.DegToRad());

            return Vector3.Distance(myPos, pos1) < Vector3.Distance(myPos, pos2) ? pos1 : pos2;
        }

        uint GetDefamationPlayer(ScriptAccessory sa)
        {
            var defamationPlayers = 0;
            for (int i = 0; i < 8; i++)
            {
                var playerState = (_pd.GetRankOfKey(i) / 2 + _top.P3.你好世界轮数 - 1 + 4) % 4;
                if (playerState != STATE_DEFAMATION) continue;
                defamationPlayers += 100 + (defamationPlayers > 0 ? i * 10 : i);
                if (defamationPlayers > 200) break;
            }

            var player1 = sa.Data.PartyList[defamationPlayers.GetDecimalDigit(0)];
            var player2 = sa.Data.PartyList[defamationPlayers.GetDecimalDigit(1)];

            var pos1 = sa.GetById(player1).Position;
            var pos2 = sa.GetById(player2).Position;

            return Vector3.Distance(myPos, pos1) < Vector3.Distance(myPos, pos2) ? player1 : player2;
        }
    }

    [ScriptMethod(name: "P3A_你好世界_轮数记录状态重置", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3158[34])$", "TargetIndex:1"],
        userControl: Debugging, suppress: 500)]
    public void P3A_你好世界_轮数记录状态重置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        sa.Method.RemoveDraw($"P3A_你好世界_初始目的地标注_R{_top.P3.你好世界轮数}.*");
        _top.P3.你好世界轮数记录 = false;
    }

    [ScriptMethod(name: "P3A_你好世界_大圈与近线传毒标注删除", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3526|3429)$"], userControl: Debugging)]
    public void P3A_你好世界_大圈与近线传毒标注删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;

        // 当且仅当自身周围发身传毒事件才删除
        var myPos = sa.Data.MyObject.Position;
        var targetPos = sa.GetById(ev.TargetId).Position;
        if (Vector3.Distance(myPos, targetPos) > 5f) return;

        sa.Method.RemoveDraw($"P3A_你好世界_近线标注_R{_top.P3.你好世界轮数}.*");
        sa.Method.RemoveDraw($"P3A_你好世界_大圈标注_R{_top.P3.你好世界轮数}.*");
    }

    [ScriptMethod(name: "P3A_你好世界_小钢铁", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(3435|3528)$"], userControl: true)]
    public void P3A_你好世界_小钢铁(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        sa.DrawCircle(ev.TargetId, 2500, 10000, $"P3A_你好世界_小钢铁_{ev.TargetId}", 5f, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P3A_你好世界_小钢铁删除", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:regex:^(3435|3528)$"], userControl: Debugging)]
    public void P3A_你好世界_小钢铁删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3) return;
        sa.Method.RemoveDraw($"P3A_你好世界_小钢铁_{ev.TargetId}");
    }

    #endregion P3A 你好世界

    #region P3B 小电视

    [ScriptMethod(name: "P3B_小电视_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31588"], userControl: Debugging)]
    public void P3B_转场_分P(Event ev, ScriptAccessory sa)
    {
        // 使用严重错误读条提前进入小电视
        _top.当前阶段 = 3.1;
        _pd.Init("P3B小电视");
        _pd.AddPriorities([2, 3, 1, 8, 4, 5, 6, 7]);
    }

    [ScriptMethod(name: "P3B_小电视_记录头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[12345678])$"],
        userControl: Debugging)]
    public void P3B_小电视_记录头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Monitor)) return;
            RecordMonitor(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordMonitor(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击12345、锁链123
        if (_top.当前阶段 != 3.1) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x05 => 50,    // 攻击5
                0x06 => 110,   // 锁链1
                0x07 => 120,   // 锁链2
                0x08 => 130,   // 锁链3
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P3B_小电视_记录头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P3.小电视头标记录 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P3B_小电视_光头扫描方向记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3159[56])$"],
        userControl: Debugging)]
    public void P3B_小电视_光头扫描方向记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        const uint CANNON_RIGHT = 31595;
        _top.P3.光头小电视方向打右 = ev.ActionId == CANNON_RIGHT;
        _top.P3.光头扫描方向记录 = true;
    }

    [ScriptMethod(name: "P3B_小电视_钢铁范围", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3159[56])$"],
        userControl: true)]
    public void P3B_小电视_钢铁范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        foreach (var member in sa.Data.PartyList)
            sa.DrawCircle(member, 4000, 6000, $"P3B_小电视_钢铁范围", 7f, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P3B_小电视_指路", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(345[23])$"],
        userControl: true, suppress: 1000)]
    public async void P3B_小电视_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        var runId = _runId;
        var hasMarker = await WaitUntilConditions([() => _top.P3.小电视头标记录], timeoutMs: 2500);
        if (runId != _runId || _top.当前阶段 != 3.1) return;
        if (!hasMarker)
        {
            sa.DebugMsg($"未在一定时间内检测到头标，启用HTDH优先级排列");
            for (int i = 0; i < sa.Data.PartyList.Count; i++)
            {
                var obj = sa.GetById(sa.Data.PartyList[i]);
                if (obj is null) continue;
                if (!((IBattleChara)obj).HasStatusAny([3452, 3453])) continue;
                _pd.AddPriority(i, 100);
            }
        }
        if (!await WaitUntilConditions([() => _top.P3.光头扫描方向记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3.1) return;

        // 打右左安全，攻1-5，锁1-3
        List<Vector3> staticPos =
        [
            new(99.0f, 0, 91.0f), new(110.0f, 0, 100.0f), new(118.0f, 0, 100.0f), new(99.0f, 0, 109.0f), new(99.0f, 0, 119.0f),
            new(93.0f, 0, 82.0f), new(86.0f, 0, 92.5f), new(86.0f, 0, 107.5f)
        ];

        var myRank = _pd.GetRankOfKey(sa.GetMyIndex());
        var myPos = staticPos[myRank];
        if (!_top.P3.光头小电视方向打右 && myRank is 0 or 3 or 4 or 5)
            myPos = myPos.FoldPointHorizon(Center.X);
        sa.DrawGuidance(myPos, 0, 10000, $"P3B_小电视_指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P3B_小电视_面向计算", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(345[23])$"], userControl: Debugging)]
    public async void P3B_小电视_面向计算(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        var runId = _runId;
        if (ev.TargetId != sa.Data.Me) return;
        const uint PLAYER_CANNON_RIGHT = 3452;

        if (!await WaitUntilConditions([() => _top.P3.光头扫描方向记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3.1) return;
        await WaitUntilConditions([() => _top.P3.小电视头标记录], timeoutMs: 3000);
        if (runId != _runId || _top.当前阶段 != 3.1) return;

        int myBindRank = _pd.GetRankOfKey(sa.GetMyIndex()) - 5;
        if (myBindRank < 0) return;

        // 基于光头扫右，玩家扫右
        var faceRegion = myBindRank switch
        {
            0 => 0,     // 锁1朝下
            1 => 3,     // 锁2朝左
            2 => 1,     // 锁3朝右
            _ => -1
        };
        if (faceRegion < 0) return;
        faceRegion += (ev.StatusId != PLAYER_CANNON_RIGHT ? 2 : 0) + (myBindRank == 0 && !_top.P3.光头小电视方向打右 ? 2 : 0);

        _top.P3.小电视玩家面向 = (faceRegion + 4) % 4;
        _top.P3.小电视玩家面向记录 = true;
    }

    [ScriptMethod(name: "P3B_小电视_面向箭头辅助绘图", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(345[23])$"], userControl: true)]
    public async void P3B_小电视_面向箭头辅助(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        if (ev.TargetId != sa.Data.Me) return;

        if (!await WaitUntilConditions([() => _top.P3.小电视玩家面向记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3.1) return;
        DrawFacingArrow(sa, _top.P3.小电视玩家面向, false, "P3B_小电视_面向箭头辅助_自身");
        DrawFacingArrow(sa, _top.P3.小电视玩家面向, true,  "P3B_小电视_面向箭头辅助_正确面向");
        return;

        void DrawFacingArrow(ScriptAccessory sa, int dir, bool isSupport, string name)
        {
            var dp = sa.DrawLine(sa.Data.Me, 0, 0, 10000, name,
                isSupport ? dir * 90f.DegToRad() : 0, 1f, 4.5f,
                (isSupport) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
            dp.FixRotation = isSupport;
            sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
        }
    }

    [ScriptMethod(name: "*P3B_小电视_自动面向辅助", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3159[56])$"], userControl: true)]
    public async void P3B_小电视_自动面向辅助(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        if (!SpecialMode) return;

        // 1. 判断进入条件
        if (!await WaitUntilConditions([() => _top.P3.小电视玩家面向记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 3.1) return;
        int myBindRank = _pd.GetRankOfKey(sa.GetMyIndex()) - 5;
        if (myBindRank < 0) return;

        var myObject = sa.Data.MyObject;
        if (myObject == null) return;

        // 2. 设置正确面向
        int correctFaceDir = _top.P3.小电视玩家面向;
        sa.DebugMsg($"小电视玩家面向应为 {correctFaceDir} ");
        float correctFaceRotation = correctFaceDir * 90f.DegToRad();

        // 3. 开启触发
        _top.P3.小电视面向辅助Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        return;

        void Action()
        {
            var myRotation = myObject.Rotation;
            var rotationDiff = MathF.Abs(myRotation.GetDiffRad(correctFaceRotation));
            if (!sa.IsMoving() && rotationDiff > 0.1f && (DateTime.Now - _top.P3.小电视面向辅助触发时间).TotalMilliseconds > 250)
            {
                _top.P3.小电视面向辅助触发时间 = DateTime.Now;
                sa.SetRotation(myObject, correctFaceRotation);
            }
        }
    }

    [ScriptMethod(name: "P3B_小电视_处理结束", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3159[56])$"],
        userControl: Debugging)]
    public void P3B_小电视_处理结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 3.1) return;
        _top.P3.小电视头标记录 = false;
        _top.P3.光头扫描方向记录 = false;
        _top.P3.小电视玩家面向记录 = false;
        sa.Method.RemoveDraw($"P3B_小电视.*");
        sa.Method.UnregistFrameworkUpdateAction(_top.P3.小电视面向辅助Framework);
    }

    #endregion P3B 小电视

    private class P3StateParams
    {
        public ulong BossId = 0;
        public int 你好世界轮数 = 0;

        public int 红塔位置 = 0;
        public int 蓝塔位置 = 0;
        public bool 大圈是红塔 = false;
        public bool 光头小电视方向打右 = false;
        public int 小电视玩家面向 = 0;

        public volatile bool 红蓝塔方位记录;
        public volatile bool 你好世界轮数记录;
        public volatile bool 小电视头标记录;
        public volatile bool 光头扫描方向记录;
        public volatile bool 小电视玩家面向记录;

        public string 小电视面向辅助Framework = "";
        public DateTime 小电视面向辅助触发时间 = DateTime.MinValue;

        public void Reset(ScriptAccessory sa)
        {
            BossId = 0;
            你好世界轮数 = 0;
            红塔位置 = 0;
            蓝塔位置 = 0;
            大圈是红塔 = false;
            光头小电视方向打右 = false;

            小电视玩家面向 = 0;
            小电视面向辅助触发时间 = DateTime.MinValue;
            sa.Method.UnregistFrameworkUpdateAction(小电视面向辅助Framework);
            小电视面向辅助Framework = "";
        }

    }


    private partial class RuntimeParams
    {
        public readonly P4StateParams P4 = new();
    }

    #region P4 蓝屏

    [ScriptMethod(name: "———————— 《P4 蓝屏》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P4_蓝屏_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P4_蓝屏_分P", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31559)$"],
        userControl: Debugging)]
    public void P4_蓝屏_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 4;
        _top.P3.Reset(sa);
        _top.P4.BossId = ev.SourceId;
    }

    [ScriptMethod(name: "P4_蓝屏_每轮波动炮初始化", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3161[05])$"], userControl: Debugging, suppress: 1000)]
    public void P4_蓝屏_每轮波动炮初始化(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        sa.Method.RemoveDraw($"P4_蓝屏_R{_top.P4.蓝屏波动炮轮数}.*");

        _top.P4.蓝屏波动炮轮数++;
        _pd.Init($"P4蓝屏R{_top.P4.蓝屏波动炮轮数}");
        _pd.AddPriorities([1, 8, 3, 6, 4, 5, 2, 7]);
        sa.DebugMsg($"现在是蓝屏波动炮 第{_top.P4.蓝屏波动炮轮数}轮");
        _top.P4.波动炮初始化记录 = true;
    }

    [ScriptMethod(name: "P4_蓝屏_波动炮八方指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3161[05])$"],
        userControl: true, suppress: 1000)]
    public async void P4_蓝屏_波动炮八方指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        if (!await WaitUntilConditions([() => _top.P4.波动炮初始化记录])) return;

        lock (_top.P4)
        {
            if (_top.P4.蓝屏波动炮轮数 > 3) return;
            List<int> partySpreadRegion = [11, 5, 13, 3, 14, 2, 12, 4];
            var pos = new Vector3(100, 0, 114f).RotateAndExtend(Center, partySpreadRegion[sa.GetMyIndex()] * 22.5f.DegToRad());
            sa.DrawGuidance(pos, 0, 5000, $"P4_蓝屏_波动炮八方指路", sa.Data.DefaultSafeColor);
            for (int i = 0; i < 8; i++)
            {
                var dp = sa.DrawLine(Center, 0, 0, 10000, $"P4_蓝屏_波动炮指引线{i}", partySpreadRegion[i] * 22.5f.DegToRad(), 20f, 20f, sa.Data.DefaultDangerColor, draw: false);
                dp.Color = i switch
                {
                    0 or 1 => new Vector4(0.1f, 0.1f, 1, 1),
                    2 or 3 => new Vector4(0.1f, 1f, 0.1f, 1),
                    _ => new Vector4(1, 0.1f, 0.1f, 1),
                };
                sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp);
            }
        }
    }

    [ScriptMethod(name: "*P4_蓝屏_波动炮八方指路移除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31614"], userControl: Debugging)]
    public void P4_蓝屏_波动炮八方指路移除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        sa.Method.RemoveDraw($"P4_蓝屏_波动炮.*");
        _top.P4.波动炮初始化记录 = false;
    }

    [ScriptMethod(name: "P4_蓝屏_地震", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3156[789]|31570)$", "TargetIndex:1"],
        userControl: true)]
    public void P4_蓝屏_地震(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        const uint CHARIOT = 31567, DONUT_1 = 31568, DONUT_2 = 31569, DONUT_3 = 31570;

        (int outScale, int innerScale, int donutCount) = ev.ActionId switch
        {
            CHARIOT => (12, 6, 1),
            DONUT_1 => (18, 12, 2),
            DONUT_2 => (24, 18, 3),
            _ => (0, 0, 4)
        };

        string prefix = "P4_蓝屏_地震月环";
        sa.Method.RemoveDraw($"{prefix}{donutCount-1}");
        if (donutCount == 4) return;

        var dp = sa.DrawDonut(Center, 0, 10000, $"{prefix}{donutCount}", outScale, innerScale, sa.Data.DefaultDangerColor, draw: false);
        dp.Color = sa.Data.DefaultDangerColor.WithW(2.5f);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp);
    }

    [ScriptMethod(name: "P4_蓝屏_波动炮分摊目标记录", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(22393)$"], userControl: Debugging)]
    public void P4_蓝屏_波动炮分摊目标记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        lock (_pd)
            _pd.AddPriority(sa.GetPlayerIdIndex((uint)ev.TargetId), 10);
    }

    [ScriptMethod(name: "P4_蓝屏_分摊绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31614"], userControl: true, suppress: 1000)]
    public void P4_蓝屏_分摊绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;

        var myPriRank = _pd.GetRankOfKey(sa.GetMyIndex());
        var mySafeBool = myPriRank is 0 or 1 or 2 or 6 ? 0 : 1;
        for (int i = 0; i < 2; i++)
        {
            var targetIdx = _pd.GetEntryAtRank(i+6).Key;
            sa.DrawRect(_top.P4.BossId, sa.Data.PartyList[targetIdx], 0, 10000,
                $"P4_蓝屏_R{_top.P4.蓝屏波动炮轮数}_分摊绘图", 0, 6, 50, (i == mySafeBool) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor);
        }
    }

    [ScriptMethod(name: "P4_蓝屏_分摊指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31614"], userControl: true, suppress: 1000)]
    public void P4_蓝屏_分摊指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        sa.DrawLine(Center, 0, 0, 6000, $"P4_蓝屏_R{_top.P4.蓝屏波动炮轮数}_分摊指引线1", 20f.DegToRad(), 20f, 20f, sa.Data.DefaultSafeColor, draw: true);
        sa.DrawLine(Center, 0, 0, 6000, $"P4_蓝屏_R{_top.P4.蓝屏波动炮轮数}_分摊指引线2", -20f.DegToRad(), 20f, 20f, sa.Data.DefaultSafeColor, draw: true);

        sa.DebugMsg(_pd.ShowPriorities());

        var myPriRank = _pd.GetRankOfKey(sa.GetMyIndex());
        var myRegion = myPriRank is 0 or 1 or 2 or 6 ? -1 : 1;
        var extend = 0;     // TODO，不同轮数分摊位置是不同的
        var myPos = new Vector3(100, 0, 114).RotateAndExtend(Center, myRegion * 20f.DegToRad(), extend);
        sa.DrawGuidance(myPos, 0, 10000, $"P4_蓝屏_R{_top.P4.蓝屏波动炮轮数}_分摊指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P4_蓝屏_第二段波动炮", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31616"], userControl: true)]
    public void P4_蓝屏_第二段波动炮(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        sa.DrawRect(ev.SourceId, 0, 10000, $"P4_蓝屏_第二段波动炮", 0, 6, 50, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P4_蓝屏_第二段波动炮移除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31616"], userControl: Debugging, suppress: 1000)]
    public void P4_蓝屏_第二段波动炮移除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        sa.Method.RemoveDraw($"P4_蓝屏_第二段波动炮");
    }

    [ScriptMethod(name: "*P4_蓝屏_屏蔽场地月环特效", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3156[689]|31570)$", "TargetIndex:1"], userControl: true)]
    public void P4_蓝屏_屏蔽特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById((uint)ev.SourceId), false);
    }

    [ScriptMethod(name: "*P4_蓝屏_屏蔽第一段波动炮特效", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31614"], userControl: true)]
    public void P4_蓝屏_屏蔽第一段波动炮特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById(ev.SourceId), false);
    }

    [ScriptMethod(name: "*P4_蓝屏_屏蔽第二段波动炮特效", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31616"], userControl: true)]
    public void P4_蓝屏_屏蔽第二段波动炮特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById(ev.SourceId), false);
    }

    [ScriptMethod(name: "*P4_蓝屏_屏蔽分摊波动炮特效", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31615"], userControl: true)]
    public void P4_蓝屏_屏蔽分摊波动炮特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 4) return;
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById(ev.SourceId), false);
    }

    #endregion P4 蓝屏

    private class P4StateParams
    {
        public ulong BossId = 0;
        public int 蓝屏波动炮轮数 = 0;
        public volatile bool 波动炮初始化记录;
        public void Reset(ScriptAccessory sa)
        {
            BossId = 0;
            蓝屏波动炮轮数 = 0;
        }

    }


    private partial class RuntimeParams
    {
        public readonly P5AStateParams P5A = new();
    }

    #region P5A 一运一传

    [ScriptMethod(name: "———————— 《P5A1 一运》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5_一运_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5_开场_分P", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31621"],
        userControl: Debugging)]
    public void P5_开场_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 5.0;
    }

    [ScriptMethod(name: "P5A1_一运_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31624"],
        userControl: Debugging)]
    public void P5A1_一运_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 5.1;

        _top.P4.Reset(sa);

        ResetSupportUnitVisibility(sa);
        _pd.Init("P5一运");
        _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);    // 依职能顺序添加优先值
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P5A1_一运_眼睛激光", eventType: EventTypeEnum.EnvControl, eventCondition: ["DirectorId:800375AC", "Id:00020001"])]
    public void P5A1_一运_眼睛激光(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var rot = ev.Index() - 1;
        var basePos = new Vector3(100, 0, 80);
        var eyePos = basePos.RotateAndExtend(Center, -45f.DegToRad() * rot);
        sa.DrawRect(eyePos, Center, 7500, 12500, "P5A1_一运_眼睛激光", 0, 16, 40, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P5A1_一运_眼睛激光删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31521"], userControl: Debugging)]
    public void P5A1_一运_眼睛激光删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        sa.Method.RemoveDraw($"P5A1_一运_眼睛激光");
    }

    [ScriptMethod(name: "P5A1_一运_远线记录", eventType: EventTypeEnum.Tether, eventCondition: ["Id:00C9"], userControl: Debugging)]
    public void P5A1_一运_远线记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;

        lock (_pd)
        {
            var targetId = ev.TargetId;
            var targetIdx = sa.GetPlayerIdIndex((uint)targetId);
            var sourceId = ev.SourceId;
            var sourceIdx = sa.GetPlayerIdIndex((uint)sourceId);
            var pdValMax = _pd.GetEntryAtRank(0, true).Value;

            // 添加优先级值前，先获得优先级字典内的最值（即检查是否添加过），将两组远线搭档分别+1000/+2000
            _pd.AddPriority(targetIdx, pdValMax >= 1000 ? 2000 : 1000);
            _pd.AddPriority(sourceIdx, pdValMax >= 1000 ? 2000 : 1000);

            _top.P5A.远线搭档记录 = true;
        }
    }

    [ScriptMethod(name: "P5A1_一运_记录头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[123467])$"],
        userControl: Debugging)]
    public void P5A1_一运_记录头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Delta)) return;
            RecordDelta(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordDelta(ScriptAccessory sa, uint mark, uint target)
    {
        // 只取攻击1234与锁链12
        if (_top.当前阶段 != 5.1) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                1 => 10,    // 攻击1
                2 => 20,    // 攻击2
                3 => 30,    // 攻击3
                4 => 40,    // 攻击4
                6 => 100,   // 锁链1
                7 => 200,   // 锁链2
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 6) return;
            sa.DebugMsg($"P5_一运_记录头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P5A.头标记录 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P5A1_一运_定位光头", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["SourceDataId:14669", "Id:7747"],
        userControl: Debugging)]
    public void P5A1_一运_定位光头(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var spos = ev.SourcePosition;
        var dir = spos.GetRadian(Center).RadianToRegion(4, isDiagDiv: true);
        _top.P5A.光头位置 = dir;
        _top.P5A.蟑螂位置 = (dir + 2) % 4;
        sa.DebugMsg($"一运光头位置：{_top.P5A.光头位置}，一运蟑螂位置：{_top.P5A.蟑螂位置}");
        _top.P5A.光头蟑螂定位 = true;
    }

    [ScriptMethod(name: "P5A1_一运_初始位置指路", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["SourceDataId:14669", "Id:7747"],
        userControl: true)]
    public async void P5A1_一运_初始位置指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var runId = _runId;

        await WaitUntilConditions([() => _top.P5A.远线搭档记录], timeoutMs: 5000);
        if (runId != _runId || _top.当前阶段 != 5.1) return;
        await WaitUntilConditions([() => _top.P5A.头标记录]);
        if (runId != _runId || _top.当前阶段 != 5.1) return;
        await WaitUntilConditions([() => _top.P5A.光头蟑螂定位]);
        if (runId != _runId || _top.当前阶段 != 5.1) return;

        var myIndex = sa.GetMyIndex();
        var myPdVal = _pd[myIndex];

        // 远线无标玩家自动匹配搭档，并修正优先级
        if (IsFarLineWithoutMarker(myPdVal))
        {
            int partnerIndex = FindFarLinePartnerIndex(myPdVal);
            int partnerChain = _pd[partnerIndex].GetDecimalDigit(2); // 1 or 2
            _pd.AddPriority(myIndex, partnerChain * 100 + 10);  // 11 or 21
            sa.DebugMsg($"远线无标玩家找到搭档：{sa.GetPlayerJobByIndex(partnerIndex)}");
        }

        // 2. 统一优先级 markerVal
        for (int i = 0; i < 8; i++)
            _pd[i] = (_pd[i] % 1000) / 10;

        int markerVal = _pd[myIndex];
        sa.DebugMsg($"经矫正，markerVal = {markerVal}");

        // 3. 计算待命点
        Vector3 wait1 = CalcWaitPoint(markerVal, isLeft: true );
        Vector3 wait2 = CalcWaitPoint(markerVal, isLeft: false);

        // 4. 画指引
        sa.DrawGuidance(wait1, 0, 5000, "P5A1_一运_待命地点1", sa.Data.DefaultSafeColor);
        sa.DrawGuidance(wait2, 0, 5000, "P5A1_一运_待命地点2", sa.Data.DefaultSafeColor);

        // 5. 重置信号量
        _top.P5A.远线搭档记录 = false;
        _top.P5A.头标记录 = false;
        _top.P5A.光头蟑螂定位 = false;

        return;

        bool IsFarLineWithoutMarker(int pd) => pd >= 1000 && pd.GetDecimalDigit(2) == 0;

        int FindFarLinePartnerIndex(int myPd)
        {
            // 千位 1 -> 找降序第3（index 2）；千位 2 -> 找降序第1（index 0）
            int thousand = myPd / 1000;
            return _pd.GetEntryAtRank(thousand == 2 ? 0 : 2, true).Key;
        }

        Vector3 CalcWaitPoint(int marker, bool isLeft)
        {
            Vector3 raw = isLeft ? new Vector3(90f, 0, 106f) : new Vector3(110f, 0, 106f);

            bool needBack  = marker is 3 or 4 or 20 or 21;      // 靠外组
            bool useOmega  = marker is 10 or 11 or 20 or 21;    // 远线组
            int  dir       = useOmega ? _top.P5A.光头位置 : _top.P5A.蟑螂位置;

            if (needBack) raw += new Vector3(0, 0, 8);
            return raw.RotateAndExtend(Center, 90f.DegToRad() * dir);
        }
    }

    [ScriptMethod(name: "P5A1_一运_记录拳头", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:regex:^(157(09|10))$"], userControl: Debugging)]
    public void P5A1_一运_记录拳头(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;

        const uint BLUE_ROCKET  = 15709;
        // const uint YELLOW_ROCKET = 15710;

        var myPos = sa.Data.MyObject.Position;

        // 1. 计算玩家四分之一半场
        if (_top.P5A.玩家四分之一半场 < 0)
            _top.P5A.玩家四分之一半场 = myPos.GetRadian(Center).RadianToRegion(4, isDiagDiv: false);

        // 2. 判断拳头四分之一半场
        int mobRegion = ev.SourcePosition.GetRadian(Center).RadianToRegion(4, isDiagDiv: false);
        if (mobRegion != _top.P5A.玩家四分之一半场) return;

        // 3. 统计
        lock (_pd)
        {
            _pd.AddActionCount();
            _top.P5A.拳头数量++;
            _top.P5A.拳头颜色 += ev.DataId() == BLUE_ROCKET ? 1 : -1;

            sa.DebugMsg($"玩家半场刷出第{_top.P5A.拳头数量}个拳头，" + $"颜色{(ev.DataId() == BLUE_ROCKET ? "蓝" : "黄")}，" + $"颜色累计值={_top.P5A.拳头颜色}");
        }

        // 4. 14 只怪（6 头标 + 8 拳头）全部刷完
        if (_pd.ActionCount != 14) return;
        _top.P5A.拳头记录 = true;
        sa.Method.RemoveDraw($"P5A1_一运_待命地点.*");
    }

    [ScriptMethod(name: "P5A1_一运_拳头待命指路", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:regex:^(157(09|10))$"],
        userControl: true, suppress: 10000)]
    public async void P5A1_一运_拳头待命指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var runId = _runId;
        await WaitUntilConditions([() => _top.P5A.拳头记录]);
        if (runId != _runId || _top.当前阶段 != 5.1) return;
        try
        {
            var myIndex = sa.GetMyIndex();
            var markerVal = _pd[myIndex];

            var isOutside = markerVal is 3 or 4 or 20 or 21;    // 攻3，攻4，锁2，禁2
            var isRemoteTetherOutside = markerVal is 20 or 21;  // 锁2，禁2

            // var myQuadrant = _top.P5A.玩家四分之一半场;
            var punchCountAtMyQuadrant = _top.P5A.拳头数量;
            var punchColorAtMyQuadrant = _top.P5A.拳头颜色;

            // 1. 内场玩家，不交换，直接站象限点
            if (!isOutside)
            {
                // isRemoteTetherOutside 决定玩家是靠近远线组（欧米茄）还是靠近近线组（蟑螂）
                Vector3 pos = GetQuadrantPoint(isRemoteTetherOutside, _top.P5A.光头位置, _top.P5A.玩家四分之一半场);
                sa.DrawGuidance(pos, 0, 5000, $"P5A1_一运_拳头", sa.Data.DefaultSafeColor);
                return;
            }

            // 2. 拳头数量不对，不绘图
            if (punchCountAtMyQuadrant != 2)
            {
                // 缺人，不给具体坐标
                sa.Method.TextInfo("观察同组拳头颜色是否交换", 4000, true);
                return;
            }

            // 3. 检测拳头是否同色，镜像换点
            bool needSwap = punchColorAtMyQuadrant != 0;
            Vector3 final = GetQuadrantPoint(isRemoteTetherOutside, _top.P5A.光头位置, _top.P5A.玩家四分之一半场);
            if (needSwap)
                final = MirrorAcrossBoss(final, _top.P5A.光头位置);
            sa.DrawGuidance(final, 0, 5000, $"P5A1_一运_拳头", sa.Data.DefaultSafeColor);
        }
        finally
        {
            _top.P5A.拳头记录 = false;
        }
        return;

        Vector3 GetQuadrantPoint(bool isRemoteTetherOutside, int omegaDir, int myQuadrant)
        {
            // 所有坐标以第0象限（右下）为原型，后面统一做象限镜像
            Vector3 raw = isRemoteTetherOutside ? new Vector3(102.7f, 0, 110f) : new Vector3(108.7f, 0, 110f);

            // Boss 在奇数方向时整体顺时针旋转 -90°
            if (omegaDir % 2 == 1)
                raw = raw.RotateAndExtend(new Vector3(109.9f, 0, 110f), -90f.DegToRad());

            raw = myQuadrant switch
            {
                1 => raw.FoldPointVertical(Center.Z),
                2 => raw.PointCenterSymmetry(Center),
                3 => raw.FoldPointHorizon(Center.X),
                _ => raw,
            };

            return raw;
        }

        Vector3 MirrorAcrossBoss(Vector3 pos, int omegaDir)
        {
            return omegaDir % 2 == 0
                ? pos.FoldPointHorizon(Center.X)
                : pos.FoldPointVertical(Center.Z);
        }
    }

    [ScriptMethod(name: "P5A1_一运_激光手旋转引导位置", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(009[CD])$"], userControl: true)]
    public void P5A1_一运_激光手旋转引导位置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        const int ICON_ROTATE_CW  = 156;   // 009C

        lock (_top.P5A.激光手方向字典)
        {
            bool    isCw    = ev.Id0() == ICON_ROTATE_CW;
            ulong   tid     = ev.TargetId;
            Vector3 tpos    = sa.GetById(tid)?.Position ?? Center;
            Vector3 baitPos = tpos.RotateAndExtend(Center, (isCw ? 5f : -5f).DegToRad(), -1f);
            int     region  = tpos.GetRadian(Center).RadianToRegion(12, isDiagDiv: true);

            sa.DebugMsg($"激光手方向字典中添加：Key: {region} / 12, Value: {baitPos}");
            _top.P5A.激光手方向字典.TryAdd(region, baitPos);

            var dp = sa.DrawCircle(baitPos, 0, 10000, $"P5A1_一运_激光手旋转引导位置", 0.5f, sa.Data.DefaultSafeColor, draw: false);
            dp.Color = sa.Data.DefaultSafeColor.WithW(3f);
            sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Circle, dp);
        }
    }

    [ScriptMethod(name: "P5A1_一运_玩家引导激光手指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31587"], userControl: true)]
    public void P5A1_一运_玩家引导激光手指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        if (ev.TargetId != sa.Data.Me) return;

        // 这一条判断会因为suppress被return回去，所以suppress的使用场景需注意，事件确认可被触发。否则就用bool。
        if (_top.P5A.第一根远线拉断) return;
        _top.P5A.第一根远线拉断 = true;
        _top.P5A.开启玩家引导激光手指路 = true;

        // 1. 基础数据
        int     myIndex = sa.GetMyIndex();
        int     marker  = _pd[myIndex];
        Vector3 myPos   = ev.TargetPosition;

        bool isShieldTarget = marker is 10 or 11;               // 锁1 禁1，需往场中被盾击
        bool isOutside      = marker is 3 or 4 or 20 or 21;     // 攻3，攻4，锁2，禁2，偏场外
        bool isBind         = marker is 10 or 20 or 11 or 21;   // 锁1，锁2，禁1，禁2

        // 2. 计算光头12方向与手臂编号
        int     omega12  = _top.P5A.光头位置 * 3;          // 0~11
        int     armUnit  = CalcArmUnit(omega12, isOutside, isBind, myPos, Center);
        _top.P5A.玩家引导激光手方位 = armUnit;

        Vector3 guidePos = isShieldTarget
            ? new Vector3(100, 0, 105).RotateAndExtend(Center, armUnit * 30f.DegToRad())
            : _top.P5A.激光手方向字典[armUnit];

        sa.DrawGuidance(guidePos, 0, 4000, isShieldTarget ? "P5A1_一运_玩家引导激光手指路_场中" : "P5A1_一运_玩家引导激光手指路_拳头", sa.Data.DefaultDangerColor);
        return;

        int CalcArmUnit(int omega12, bool outside, bool bind, Vector3 myPos, Vector3 center)
        {
            Vector3 omegaPos = new Vector3(100, 0, 120).RotateAndExtend(center, omega12 * 30f.DegToRad());
            bool isRight = IsAtRight(omegaPos, myPos, center);
            // 3-bit 编码
            int code = (outside ? 4 : 0) | (isRight ? 2 : 0) | (bind ? 1 : 0);

            return code switch
            {
                0b111 => (omega12 + 1)  % 12,
                0b110 => (omega12 + 5)  % 12,
                0b101 => (omega12 + 11) % 12,
                0b100 => (omega12 + 7)  % 12,
                0b010 => (omega12 + 3)  % 12,
                0b000 => (omega12 + 9)  % 12,

                0b011 => (omega12 + 3)  % 12,
                0b001 => (omega12 + 9)  % 12,
                _     => -1
            };
        }

        bool IsAtRight(Vector3 posReference, Vector3 posTarget, Vector3 posCenter) =>
            posTarget.GetRadian(posCenter).GetDiffRad(posReference.GetRadian(posCenter)) > 0;
    }

    [ScriptMethod(name: "P5A1_一运_玩家引导激光手指路刷新", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31482"],
        userControl: Debugging, suppress: 10000)]
    public void P5A1_一运_玩家引导激光手指路刷新(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        sa.Method.RemoveDraw($"P5A1_一运_玩家引导激光手指路.*");

        if (!_top.P5A.开启玩家引导激光手指路) return;

        var myIndex = sa.GetMyIndex();
        var markerVal = _pd[myIndex];
        var isShieldTarget = markerVal is 10 or 11;
        if (isShieldTarget) return;

        sa.DebugMsg($"玩家引导激光手方位为：{_top.P5A.玩家引导激光手方位} / 12");
        Vector3 armUnitPos = _top.P5A.激光手方向字典[_top.P5A.玩家引导激光手方位];

        sa.DrawGuidance(armUnitPos, 0, 4000, $"P5A1_一运_引导拳头", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5A1_一运_转转手引导指路删除", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31600"],
        userControl: Debugging, suppress: 10000)]
    public void P5A1_一运_转转手引导指路删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        sa.Method.RemoveDraw($"P5A1_一运_引导拳头");
    }

    [ScriptMethod(name: "P5A1_一运_玩家场中盾引导指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31482"],
        userControl: true, suppress: 10000)]
    public void P5A1_一运_玩家场中盾引导指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var myIndex = sa.GetMyIndex();
        var markerVal = _pd[myIndex];

        if (markerVal is not 10 and not 11) return;
        var myArmUnit = _top.P5A.玩家引导激光手方位;

        var centerBiasPos = new Vector3(100, 0, 105).RotateAndExtend(Center, myArmUnit * 30f.DegToRad());
        sa.DrawGuidance(centerBiasPos, 0, 3000, $"P5A1_一运_场中盾连击引导", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5A1_一运_转转手引导后近线待命指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31600"],
        userControl: true, suppress: 10000)]
    public void P5A1_一运_转转手引导后近线待命指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var myIndex = sa.GetMyIndex();
        var markerVal = _pd[myIndex];

        if (markerVal is not 1 and not 2 and not 3 and not 4) return;
        var myArmUnit = _top.P5A.玩家引导激光手方位;

        var standByPos = new Vector3(100, 0, 114).
            RotateAndExtend(Center, MathF.Round((float)myArmUnit * 2 / 3) * 45f.DegToRad());
        sa.DrawGuidance(standByPos, 0, 6000, $"P5A1_一运_转转手引导后近线待命指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5A1_一运_光头左右扫描记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[89])$"],
        userControl: Debugging)]
    public void P5A1_一运_光头左右扫描记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        const uint OMEGA_RIGHT_CANNON = 31638;
        _top.P5A.光头左右扫描 = ev.ActionId == OMEGA_RIGHT_CANNON ? 1 : 2;
    }

    [ScriptMethod(name: "P5A1_一运_玩家小电视Buff记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(345[23])$"],
        userControl: Debugging)]
    public void P5A1_一运_玩家小电视Buff记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var tidx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        _pd.AddPriority(tidx, 100);    // 小电视点名+100
        const uint PLAYER_RIGHT_CANNON = 3452;
        _top.P5A.玩家左右扫描 = ev.StatusId == PLAYER_RIGHT_CANNON ? 1 : 2; // 右刀1，左刀2
    }

    [ScriptMethod(name: "P5A1_一运_盾连击目标记录", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31528", "TargetIndex:1"],
        userControl: Debugging)]
    public void P5A1_一运_盾连击目标记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        sa.Method.RemoveDraw($"P5A1_一运_场中盾连击引导");
        var tidx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        _pd.AddPriority(tidx, 1000);    // 盾连击目标+1000
        _top.P5A.盾连击记录 = true;
    }

    [ScriptMethod(name: "P5A1_一运_分摊与小电视指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31528"],
        userControl: true)]
    public async void P5A1_一运_分摊与小电视指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        var runId = _runId;
        await WaitUntilConditions([() => _top.P5A.盾连击记录], timeoutMs: 1000);
        if (runId != _runId || _top.当前阶段 != 5.1) return;

        try
        {
            int myIndex   = sa.GetMyIndex();
            int myPriVal  = _pd[myIndex];
            int markerVal = myPriVal % 100;          // 仅头标

            // 1. 近线组直接退出
            if (markerVal is 1 or 2 or 3 or 4) return;

            // 2. 是否同目标，小电视点名+100、盾连击+1000
            bool isSameTarget = _pd.GetEntryAtRank(0, true).Value >= 1100;

            // 3. 计算原始坐标（以光头在C、右刀为基准）
            Vector3 shieldPos = new(99f + (isSameTarget ? -3.5f : 0), 0, 115f);
            Vector3 stackPos  = new(99f + (isSameTarget ? 0 : -3.5f), 0, 100f);
            sa.DebugMsg($"分摊位置：{stackPos}，盾连击位置：{shieldPos}");

            // 4. 左右刀镜像
            if (_top.P5A.光头左右扫描 == 2)   // 1 右 2 左
            {
                shieldPos = shieldPos.FoldPointHorizon(Center.X);
                stackPos  = stackPos.FoldPointHorizon(Center.X);
            }

            // 5. 旋转到光头当前方向
            float rotRad = _top.P5A.光头位置 * 90f.DegToRad();
            shieldPos = shieldPos.RotateAndExtend(Center, rotRad);
            stackPos  = stackPos.RotateAndExtend(Center, rotRad);

            // 6. 画指引
            bool isShield = myPriVal / 1000 == 1;
            sa.DrawGuidance(isShield ? shieldPos : stackPos, 0, 5000, isShield ? "P5A1_一运_盾连击指路" : "P5A1_一运_分摊指路", sa.Data.DefaultSafeColor);

            // 7. 画小电视面向辅助
            bool isTv = myPriVal % 1000 >= 100;
            if (isTv)
            {
                int faceDir = (_top.P5A.光头位置 + (_top.P5A.光头左右扫描 != _top.P5A.玩家左右扫描 ? 2 : 0)) % 4;
                DrawFacingArrow(sa, faceDir, true,  "P5A1_一运_小电视面向辅助_正确面向");
                DrawFacingArrow(sa, faceDir, false, "P5A1_一运_小电视面向辅助_自身");
                sa.Method.TextInfo("小电视，站在外侧", 3000, true);
            }
            else
            {
                sa.Method.TextInfo("躲避小电视，站在内侧", 3000, true);
            }

        }
        finally
        {
            _top.P5A.盾连击记录 = false;
        }
        return;

        void DrawFacingArrow(ScriptAccessory sa, int dir, bool isSupport, string name)
        {
            var dp = sa.DrawLine(sa.Data.Me, 0, 0, 5000, name,
                isSupport ? dir * 90f.DegToRad() : 0, 1f, 4.5f,
                (isSupport) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
            dp.FixRotation = isSupport;
            sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
        }
    }

    [ScriptMethod(name: "*P5A1_一运_小电视自动面向辅助", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[89])$"], userControl: true)]
    public void P5A1_一运_小电视自动面向辅助(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        if (!SpecialMode) return;

        // 1. 判断进入条件
        int  myIndex  = sa.GetMyIndex();
        int  myPriVal = _pd[myIndex];
        bool isTv     = myPriVal % 1000 >= 100;
        if (!isTv) return;

        var myObject = sa.Data.MyObject;
        if (myObject == null) return;

        // 2. 设置正确面向
        int correctFaceDir = (_top.P5A.光头位置 + (_top.P5A.光头左右扫描 != _top.P5A.玩家左右扫描 ? 2 : 0)) % 4;
        float correctFaceRotation = correctFaceDir * 90f.DegToRad();

        // 3. 开启触发
        _top.P5A.小电视面向辅助Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        return;

        void Action()
        {
            var myRotation = myObject.Rotation;
            var rotationDiff = MathF.Abs(myRotation.GetDiffRad(correctFaceRotation));
            if (!sa.IsMoving() && rotationDiff > 0.1f && (DateTime.Now - _top.P5A.小电视面向辅助触发时间).TotalMilliseconds > 250)
            {
                _top.P5A.小电视面向辅助触发时间 = DateTime.Now;
                sa.SetRotation(myObject, correctFaceRotation);
            }
        }
    }

    [ScriptMethod(name: "P5A1_一运_小电视自动面向辅助关闭", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3163[89])$"], userControl: Debugging)]
    public void P5A1_一运_小电视自动面向辅助关闭(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        sa.Method.UnregistFrameworkUpdateAction(_top.P5A.小电视面向辅助Framework);
    }

    [ScriptMethod(name: "P5A1_一运_绘图删除准备一传", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31529)$"],
        userControl: Debugging)]
    public void P5A1_一运_绘图删除准备一传(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.1) return;
        _top.当前阶段 = 5.15;
        sa.Method.RemoveDraw("P5A1_一运.*");

        for (int i = 0; i < 8; i++)
        {
            _pd[i] %= 100;    // 保留个位与十位，即删除小电视与盾连击记录
        }
        sa.DebugMsg($"一传：经矫正，{_pd.ShowPriorities()}");
    }

    [ScriptMethod(name: "———————— 《P5A2 一传》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5A2_一传_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5A2_一传_蟑螂左右刀记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[67])$"],
        userControl: Debugging)]
    public void P5A2_一传_蟑螂左右刀记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.15) return;
        const uint BEETLE_RIGHT_CLEAVE = 31636;
        _top.P5A.蟑螂左右刀 = ev.ActionId == BEETLE_RIGHT_CLEAVE ? 1 : 2;
        _top.P5A.蟑螂左右刀记录 = true;
    }

    [ScriptMethod(name: "P5A2_一传_蟑螂左右刀", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[67])$"],
        userControl: true)]
    public void P5A2_一传_蟑螂左右刀(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.15) return;
        const uint BEETLE_RIGHT_CLEAVE = 31636;
        var rot = ev.ActionId == BEETLE_RIGHT_CLEAVE ? -float.Pi / 2 : float.Pi / 2;
        sa.DrawFan(ev.SourceId, 0, 10000, $"P5A2_一传_蟑螂左右刀", 210f.DegToRad(), rot, 90, 0, sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P5A2_一传_指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[67])$"],
    userControl: true)]
    public async void P5A25_一传_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.15) return;
        if (!await WaitUntilConditions([() => _top.P5A.蟑螂左右刀记录], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 5.15) return;
        try
        {
            int myIndex = sa.GetMyIndex();
            int marker  = _pd[myIndex];

            // 1. 配置表：marker -> 坐标（以蟑螂右刀、蟑螂在C为基准）
            // 后续只改这里即可
            Vector3[] basePos =
            {
                new(98f,   0, 119f),    // 1   Atk1   FarTarget
                new(89.4f, 0, 83.8f),   // 2   Atk2   FarTarget
                new(91.1f, 0, 111.1f),  // 3   Atk3   NearTarget
                new(86.3f, 0, 113.7f),  // 4   Atk4   NearTarget
                new(80.5f, 0, 100f),    // 10  Bind1  FarSource
                new(93.5f, 0, 100f),    // 20  Bind2  NearSource
                new(83.8f, 0, 89f),     // 11  Stop1  Idle
                new(83.8f, 0, 89f)      // 21  Stop2  Idle
            };

            // 2. 自动映射：marker到索引
            List<int> map = [1, 2, 3, 4, 10, 20, 11, 21]; // 与 basePos 下标一一对应
            int idx = map.IndexOf(marker);
            if (idx < 0)
            {
                sa.DebugMsg($"玩家标点信息{marker}读取错误");
                return;
            }

            Vector3 pos = basePos[idx];

            const int BEETLE_RIGHT_CLEAVE_RECORD = 1;
            // 3. 左右刀镜像
            if (_top.P5A.蟑螂左右刀 != BEETLE_RIGHT_CLEAVE_RECORD)          // 1 右 2 左
                pos = pos.FoldPointHorizon(Center.X);

            // 4. 方位旋转
            pos = pos.RotateAndExtend(Center, _top.P5A.蟑螂位置 * 90f.DegToRad());
            sa.DrawGuidance(pos, 0, 5000, "P5A2_一传_指路", sa.Data.DefaultSafeColor);
        }
        finally
        {
            _top.P5A.蟑螂左右刀记录 = false;
        }
    }

    [ScriptMethod(name: "P5A2_一传_指路移除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3163[67])$"],
        userControl: Debugging)]
    public void P5A2_一传_指路移除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.15) return;
        sa.Method.RemoveDraw("P5A2_一传.*");
    }

    #endregion P5A 一运一传

    private class P5AStateParams
    {
        public int 蟑螂位置 = 0;
        public int 光头位置 = 0;
        public int 玩家四分之一半场 = -1;
        public int 拳头数量 = 0;
        public int 拳头颜色 = 0;
        public int 玩家引导激光手方位 = 0;
        public int 光头左右扫描 = 0;
        public int 玩家左右扫描 = 0;
        public int 蟑螂左右刀 = 0;

        public Dictionary<int, Vector3> 激光手方向字典 = new();

        public bool 开启玩家引导激光手指路 = false;
        public bool 第一根远线拉断 = false;

        public volatile bool 远线搭档记录;
        public volatile bool 头标记录;
        public volatile bool 光头蟑螂定位;
        public volatile bool 拳头记录;
        public volatile bool 盾连击记录;
        public volatile bool 蟑螂左右刀记录;

        public string 小电视面向辅助Framework = "";
        public DateTime 小电视面向辅助触发时间 = DateTime.MinValue;

        // 一键重置方法
        public void Reset(ScriptAccessory sa)
        {
            蟑螂位置 = 0;
            光头位置 = 0;
            玩家四分之一半场 = -1;
            拳头数量 = 0;
            拳头颜色 = 0;
            玩家引导激光手方位 = 0;
            光头左右扫描 = 0;
            玩家左右扫描 = 0;
            蟑螂左右刀 = 0;

            开启玩家引导激光手指路 = false;
            第一根远线拉断 = false;

            激光手方向字典 = new Dictionary<int, Vector3>();
            小电视面向辅助触发时间 = DateTime.MinValue;

            sa.Method.UnregistFrameworkUpdateAction(小电视面向辅助Framework);
            小电视面向辅助Framework = "";
        }

    }


    private partial class RuntimeParams
    {
        public readonly P5BStateParams P5B = new();
    }

    #region P5B 二运二传

    [ScriptMethod(name: "———————— 《P5B1 二运》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5B1_二运_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5B1_二运_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:32788"],
        userControl: Debugging)]
    public void P5B1_二运_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 5.2;

        _top.P5A.Reset(sa);

        ResetSupportUnitVisibility(sa);
        _pd.Init("P5二运");
        _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);    // 依职能顺序添加优先值
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P5B1_二运_获取男人位置", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:7747", "SourceDataId:15720"], userControl: Debugging)]
    public void P5B1_二运_获取男人位置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.2) return;
        var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(16, isDiagDiv: true);
        _top.P5B.男人方位 = region;
        sa.DebugMsg($"P5B1_二运_获取男人位置：{region} / 16");
    }

    [ScriptMethod(name: "P5B1_二运_获取远近线", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(342[78])$"], userControl: Debugging, suppress: 1000)]
    public void P5B1_二运_获取远近线(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.2) return;
        const uint MID_GLITCH = 3427, REMOTE_GLITCH = 3428;
        _top.P5B.协作程序是远线 = ev.StatusId == REMOTE_GLITCH;
        sa.DebugMsg($"记录下协作程序是 {(_top.P5B.协作程序是远线 ? "远" : "近")} 线");
    }

    [ScriptMethod(name: "P5B1_二运_获取八方头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1234678]|11|12)$"],
        userControl: Debugging)]
    public void P5B1_二运_获取八方头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Sigma)) return;
            RecordSigma(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordSigma(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击1234、锁链123、大饼
        if (_top.当前阶段 != 5.2) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x06 => 80,   // 锁链1
                0x07 => 70,   // 锁链2
                0x08 => 60,   // 锁链3
                0x11 or 0x12 => 50,   // 方块/大饼
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P5B1_二运_获取八方头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P5B.八方头标记录完毕 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P5B1_二运_八方波动炮站位", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31603)$"],
        userControl: true)]
    public async void P5B1_二运_八方波动炮站位(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.2) return;
        if (!await WaitUntilConditions([() => _top.P5B.八方头标记录完毕], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 5.2) return;
        // 以男人方位为南，逆时针增加
        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        var myRegion = (_top.P5B.男人方位 + 1 + myPriValRank * 2) % 16;
        _top.P5B.玩家八方方位 = myRegion;
        sa.DebugMsg($"P5B1_二运_八方波动炮站位：玩家八方方位为 {myRegion} / 16");

        var basePos = new Vector3(100f, 0f, _top.P5B.协作程序是远线 ? 119.75f : 111.75f);
        var myExtend = myPriValRank switch
        {
            0 or 7 when !_top.P5B.协作程序是远线 => 1,
            1 or 6 when _top.P5B.协作程序是远线 => -1,
            _ => 0
        };
        var myPos = basePos.RotateAndExtend(Center, myRegion * 22.5f.DegToRad(), myExtend);
        sa.DrawGuidance(myPos, 0, 10000, $"P5B1_二运_八方波动炮站位", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5B1_二运_八方波动炮结束", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31603)$"],
        userControl: Debugging)]
    public void P5B1_二运_八方波动炮结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.2) return;
        sa.Method.RemoveDraw("P5B1_二运_八方波动炮站位");
        _top.P5B.八方头标记录完毕 = false;
        _top.当前阶段 = 5.21;
    }

    [ScriptMethod(name: "P5B1_二运_塔收集", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["Operate:Add", "DataId:regex:^(201324[56])$"],
        userControl: Debugging)]
    public void P5B1_二运_塔收集(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.21) return;
        const uint DOUBLE_TOWER = 2013246;
        lock (_top.P5B.塔方位类型字典)
        {
            var isDoubleTower = ev.DataId() == DOUBLE_TOWER;
            var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(16, isDiagDiv: true);
            _top.P5B.塔方位类型字典.TryAdd(region, isDoubleTower);
            sa.DebugMsg($"P5B1_二运_塔收集：方位 {region} 的 {(isDoubleTower ? "双" : "单")}人塔");

            if ((_top.P5B.塔方位类型字典.Count == 5 && _top.P5B.协作程序是远线) || (_top.P5B.塔方位类型字典.Count == 6 && !_top.P5B.协作程序是远线))
                _top.P5B.塔方位记录完毕 = true;
        }
    }

    [ScriptMethod(name: "P5B1_二运_踩塔击退点", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["DataId:regex:^(201324[56])$"],
        userControl: true, suppress: 1000)]
    public async void P5B1_二运_踩塔击退点(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.21) return;
        if (!await WaitUntilConditions([() => _top.P5B.塔方位记录完毕])) return;
        _top.P5B.玩家踩塔方位 = _top.P5B.FindPlayerTower(sa);
        var basePos = new Vector3(100, 0, 102.5f);
        var rad = _top.P5B.玩家踩塔方位 * 22.5f.DegToRad();
        var myKnockBackPos = basePos.RotateAndExtend(Center, rad);
        sa.DrawGuidance(myKnockBackPos, 0, 10000, $"P5B1_二运_踩塔击退点", sa.Data.DefaultSafeColor);
        sa.DrawLine(Center, 0, 0, 10000, $"P5B1_二运_踩塔击退指引线", rad, 20f, 20f, sa.Data.DefaultSafeColor);

        // 适配 BBY 的标点节奏，提前进入二运后半
        _top.当前阶段 = 5.25;
        _pd.Init("P5二传");
        _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);    // 依职能顺序添加优先值
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P5B1_二运_踩塔位置提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31534)$"],
        userControl: true, suppress: 1000)]
    public void P5B1_二运_踩塔位置提示(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        var text = _top.P5B.协作程序是远线 ? "站在场边将线拉长" : "站在塔中间";
        sa.Method.TextInfo(text, 3000);
    }

    [ScriptMethod(name: "P5B1_二运_踩塔击退后删除绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31534)$"],
        userControl: Debugging)]
    public void P5B1_二运_踩塔击退后删除绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        sa.Method.RemoveDraw("P5B1_二运_踩塔.*");
        _top.P5B.塔方位记录完毕 = false;
    }

    [ScriptMethod(name: "P5B1_二运_塔消失转阶段（废弃）", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["Operate:Remove", "DataId:regex:^(201324[56])$"],
        userControl: Debugging, suppress: 1000)]
    public void P5B1_二运_塔消失转阶段(Event ev, ScriptAccessory sa)
    {
        // if (_top.当前阶段 != 5.25) return;
        // _top.当前阶段 = 5.25;
        // _pd.Init("P5二传");
        // _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);    // 依职能顺序添加优先值
        // sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "———————— 《P5B2 二传》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5B2_二传_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5B2_二传_获取转圈头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1234679]|10)$"],
        userControl: Debugging)]
    public void P5B2_二传_获取转圈头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Sigma)) return;
            RecordSigmaWorld(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordSigmaWorld(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击1234、锁链12、禁止12
        if (_top.当前阶段 != 5.25) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x06 => 100,   // 锁链1
                0x07 => 110,   // 锁链2
                0x09 => 200,   // 禁止1
                0x10 => 210,   // 禁止2
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P5B2_二传_获取转圈头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P5B.转圈头标记录完毕 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P5B2_二传_获取女人位置与技能", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:7747", "SourceDataId:15720"], userControl: Debugging)]
    public void P5B2_二传_获取女人位置与技能(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(8, isDiagDiv: true);
        _top.P5B.女人方位 = region;
        _top.P5B.二传女人Id = ev.SourceId;
        var obj = sa.GetById(ev.SourceId);
        if (obj == null) return;
        var transId = sa.GetTransformationId(obj);
        sa.DebugMsg($"获得女人TransformationId为：{transId}");
        if (transId == null) return;

        const byte WOMAN_CROSS = 0, WOMAN_HOTWING = 4;
        _top.P5B.女人是十字外安全 = transId != WOMAN_HOTWING;

        sa.DebugMsg($"P5B2_二传_获取女人位置与技能：{region} / 8，{(_top.P5B.女人是十字外安全 ? "十字外安全" : "辣翅内安全")}");
        _top.P5B.女人技能记录完毕 = true;
    }

    [ScriptMethod(name: "P5B2_二传_获取圆环旋转方向", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(009[CD])$"], userControl: Debugging)]
    public void P5B2_二传_获取圆环旋转方向(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        const int ICON_ROTATE_CW  = 156;   // 009C
        _top.P5B.圆环是顺时针 = ev.Id0() == ICON_ROTATE_CW;
        sa.DebugMsg($"P5B2_二传_获取圆环旋转方向：{(_top.P5B.圆环是顺时针 ? "顺" : "逆")}时针");
        _top.P5B.圆环方向记录完毕 = true;
    }

    [ScriptMethod(name: "P5B2_二传_圆环直线与起跑位置", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(009[CD])$"], userControl: true)]
    public async void P5B2_二传_圆环直线与起跑位置(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        if (!await WaitUntilConditions([
            () => _top.P5B.圆环方向记录完毕,
            () => _top.P5B.女人技能记录完毕,
            () => _top.P5B.转圈头标记录完毕
        ])) return;

        // 女人方位边缘，逆时针22.5deg，为禁1、禁2、攻1起跑点；中心镜像过去，是其余人起跑点
        var startPos = new Vector3(100, 0, 119.5f).RotateAndExtend(Center,
            _top.P5B.女人方位 * 45f.DegToRad() + (_top.P5B.圆环是顺时针 ? 22.5f : -22.5f).DegToRad());

        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        if (myPriValRank is 1 or 2 or 3 or 4 or 5)
            startPos = startPos.PointCenterSymmetry(Center);
        sa.DrawGuidance(startPos, 0, 10000, $"P5B2_二传_圆环直线与起跑位置_起跑位置", sa.Data.DefaultSafeColor);

        var dp = sa.DrawRect(ev.SourceId, 0, 10000, $"P5B2_二传_圆环直线与起跑位置_圆环直线", 0, 12, 50, sa.Data.DefaultDangerColor);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp);
    }

    [ScriptMethod(name: "P5B2_二传_获得圆环Id", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(31631)$"], userControl: Debugging)]
    public void P5B2_二传_获得圆环Id(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        _top.P5B.圆环Id = ev.SourceId;
    }

    [ScriptMethod(name: "P5B2_二传_圆环释放第一条", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31631)$", "TargetIndex:1"], userControl: Debugging)]
    public void P5B2_二传_圆环释放第一条(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;

        _top.P5B.圆环方向记录完毕 = false;
        _top.P5B.女人技能记录完毕 = false;
        _top.P5B.转圈头标记录完毕 = false;

        sa.Method.RemoveDraw($"P5B2_二传_圆环直线与起跑位置_圆环直线");
        sa.Method.RemoveDraw($"P5B2_二传_圆环直线与起跑位置_起跑位置");
    }

    [ScriptMethod(name: "P5B2_二传_圆环攻击绘图", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(31631)$", "TargetIndex:1"], userControl: true)]
    public void P5B2_二传_圆环攻击绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;

        for (int i = 0; i < 13; i++)
        {
            var rotation = _top.P5B.女人方位 * 45f.DegToRad() + (i + 1) * 9f.DegToRad() * (_top.P5B.圆环是顺时针 ? -1 : 1);
            var dp = sa.DrawRect(Center, 0, 10000, $"P5B2_二传_圆环攻击绘图{i}", rotation, 10, 60, sa.Data.DefaultDangerColor, draw: false);
            dp.Color = sa.Data.DefaultDangerColor.WithW(0.25f);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp);
        }
    }

    [ScriptMethod(name: "P5B2_二传_圆环攻击绘图删除", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(31632)$", "TargetIndex:1"], userControl: Debugging)]
    public void P5B2_二传_圆环攻击绘图删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        sa.Method.RemoveDraw($"^(P5B2_二传_圆环攻击绘图{_top.P5B.圆环攻击次数})$");
        _top.P5B.圆环攻击次数++;
    }

    [ScriptMethod(name: "P5B2_二传_女人攻击范围绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31631)$", "TargetIndex:1"], userControl: true)]
    public void P5B2_二传_女人攻击范围绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        if (_top.P5B.女人是十字外安全)
        {
            var dp1 = sa.DrawRect(_top.P5B.二传女人Id, 0, 5500, $"P5B2_二传_女人攻击范围_女十字1", 0, 10, 60, sa.Data.DefaultDangerColor, draw: false);
            var dp2 = sa.DrawRect(_top.P5B.二传女人Id, 0, 5500, $"P5B2_二传_女人攻击范围_女十字2", float.Pi / 2, 10, 60, sa.Data.DefaultDangerColor, draw: false);
            dp1.Color = sa.Data.DefaultDangerColor.WithW(2.5f);
            dp2.Color = sa.Data.DefaultDangerColor.WithW(2.5f);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp1);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp2);
        }
        else
        {
            var dp3 = sa.DrawDonut(_top.P5B.二传女人Id, 0, 5500, $"P5B2_二传_女人攻击范围_女辣翅", 60, 8, sa.Data.DefaultDangerColor, draw: false);
            dp3.Color = sa.Data.DefaultDangerColor.WithW(2.5f);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.HotWing, dp3);
        }
    }

    [ScriptMethod(name: "P5B2_二传_穿入或停留提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31631)$", "TargetIndex:1"], userControl: true)]
    public void P5B2_二传_穿入或停留提示(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        var text = _top.P5B.女人是十字外安全 ? "停停停" : "穿穿穿";
        sa.Method.TextInfo(text, 1500, true);
    }

    [ScriptMethod(name: "*P5B2_二传_女人十字暂时移除大圆环", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31631)$", "TargetIndex:1"], userControl: true)]
    public void P5B2_二传_女人十字暂时移除大圆环(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        if (!SpecialMode) return;
        if (!_top.P5B.女人是十字外安全) return;
        sa.DebugMsg($"女人是十字，暂时移除大圆环");
        sa.WriteVisible(sa.GetById(_top.P5B.圆环Id), false);
    }

    [ScriptMethod(name: "P5B2_二传_女人释放技能", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3153[123])$", "TargetIndex:1"], userControl: Debugging, suppress: 1000)]
    public void P5B2_二传_女人释放技能(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        _top.P5B.女人十字辣翅释放完毕 = true;
        sa.Method.RemoveDraw($"P5B2_二传_女人攻击范围.*");
        if (!_top.P5B.女人是十字外安全) return;
        sa.Method.TextInfo("穿穿穿", 1500, true);
        if (!SpecialMode) return;
        sa.WriteVisible(sa.GetById(_top.P5B.圆环Id), true);
    }

    [ScriptMethod(name: "P5B2_二传_指路", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3153[123])$", "TargetIndex:1"], userControl: true, suppress: 1000)]
    public async void P5B2_二传_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        if (!await WaitUntilConditions([() => _top.P5B.女人十字辣翅释放完毕])) return;

        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        const int ATK1 = 0, ATK2 = 1, ATK3 = 2, ATK4 = 3;
        const int BIND1 = 4, BIND2 = 5, STOP1 = 6, STOP2 = 7;

        var myBasePos = myPriValRank switch
        {
            ATK1 => new Vector3(80.5f, 0, 100f),
            ATK2 => new Vector3(119.5f, 0, 100f),
            ATK3 => new Vector3(98f, 0, 89f),
            ATK4 => new Vector3(94.74f, 0, 81.74f),
            BIND1 => new Vector3(110f, 0, 100f),
            BIND2 => new Vector3(105.26f, 0, 81.74f),
            STOP1 => new Vector3(111.34f, 0, 116.22f),
            STOP2 => new Vector3(88.66f, 0, 116.22f),
        };

        if (!_top.P5B.圆环是顺时针 && myPriValRank is ATK1 or ATK2 or BIND1)
            myBasePos = myBasePos.FoldPointHorizon(Center.X);

        var rotation = _top.P5B.女人方位 * 45f.DegToRad();
        var safePos = myBasePos.RotateAndExtend(Center, rotation);
        sa.DrawGuidance(safePos, 0, 10000, $"P5B2_二传_指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5A2_二传_处理结束", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(31625|33040)$"],
        userControl: Debugging)]
    public void P5A2_二传_处理结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.25) return;
        sa.Method.RemoveDraw("P5B2_二传.*");
        _top.P5B.女人十字辣翅释放完毕 = false;
    }

    #endregion 二运二传

    private class P5BStateParams
    {
        public bool 协作程序是远线 = false;
        public int 男人方位 = 0;
        public int 玩家八方方位 = 0;
        public int 玩家踩塔方位 = 0;
        public Dictionary<int, bool> 塔方位类型字典 = new();    // 方位、是否是双人塔
        public volatile bool 八方头标记录完毕;
        public volatile bool 塔方位记录完毕;

        public int 女人方位 = 0;
        public bool 女人是十字外安全 = false;
        public bool 圆环是顺时针 = false;
        public ulong 圆环Id = 0;
        public ulong 二传女人Id = 0;
        public int 圆环攻击次数 = 0;
        public volatile bool 转圈头标记录完毕;
        public volatile bool 圆环方向记录完毕;
        public volatile bool 女人技能记录完毕;
        public volatile bool 女人十字辣翅释放完毕;

        public void Reset(ScriptAccessory sa)
        {
            协作程序是远线 = false;
            男人方位 = 0;
            玩家八方方位 = 0;
            玩家踩塔方位 = 0;
            塔方位类型字典 = new Dictionary<int, bool>();    // 方位、是否是双人塔

            女人方位 = 0;
            女人是十字外安全 = false;
            圆环是顺时针 = false;
            圆环Id = 0;
            二传女人Id = 0;
            圆环攻击次数 = 0;
        }

        public int FindPlayerTower(ScriptAccessory sa)
        {
            int[] towerRegionOffsets = [2, 1, -2, -1];

            int bestTower = -1;
            int highestScore = -1;

            foreach (int offset in towerRegionOffsets)
            {
                int region = (玩家八方方位 + offset + 16) % 16;
                if (!塔方位类型字典.TryGetValue(region, out bool isDoubleTower))
                    continue;
                sa.DebugMsg($"检测到 方位{region} 存在 {(isDoubleTower ? "双" : "单")}人塔");
                int score = 1 + (isDoubleTower ? 10 : 0);
                if (score <= highestScore) continue;
                highestScore = score;
                bestTower = region;
                if (isDoubleTower) break;
            }

            sa.DebugMsg($"玩家所需踩塔：{bestTower}");
            return bestTower;
        }
    }


    private partial class RuntimeParams
    {
        public readonly P5CStateParams P5C = new();
    }

    #region P5C 三运三传

    [ScriptMethod(name: "———————— 《P5C1 三运》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5C1_三运_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5C1_三运_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:32789"],
        userControl: Debugging)]
    public void P5C1_三运_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 5.3;

        _top.P5B.Reset(sa);

        ResetSupportUnitVisibility(sa);
        _pd.Init("P5三运");
        _pd.AddPriorities([0, 1, 2, 3, 4, 5, 6, 7]);    // 依职能顺序添加优先值
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P5C1_三运_获取男女组合技", eventType: EventTypeEnum.PlayActionTimeline,
        eventCondition: ["Id:7747", "SourceDataId:regex:^(15721|15722)$"], userControl: Debugging)]
    public void P5C1_三运_获取男女组合技(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        const uint OMEGA_MALE = 15721, OMEGA_FEMALE = 15722, OMEGA_BALD = 14669;
        const byte MAN_CHARIOT = 0, MAN_DONUT = 4, WOMAN_CROSS = 0, WOMAN_HOTWING = 4;

        lock (_top.P5C.组合技记录)
        {
            if (_top.P5C.组合技记录.Count >= 6) return;
            var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(4);
            IGameObject? obj = sa.GetById(ev.SourceId);
            if (obj == null) return;
            var transId = sa.GetTransformationId(obj);
            var dataId = obj.DataId;
            var isFirstRound = _top.P5C.组合技记录.Count < 2;

            var skillId = (dataId == OMEGA_FEMALE ? 8 : 0) + (transId == 4 ? 4 : 0) + region;
            _top.P5C.组合技记录.TryAdd(region, (skillId, isFirstRound));
            sa.DebugMsg($"在方位 {region} 有第 {(isFirstRound ? "一" : "二")} 轮技能，技能ID {skillId}");
            if (_top.P5C.组合技记录.Count != 4) return;
            _top.P5C.男女人组合技记录完毕 = true;
        }
    }

    [ScriptMethod(name: "P5C1_三运_获取光头组合技和安全点", eventType: EventTypeEnum.StartCasting,
        eventCondition: ["ActionId:regex:^(3164[34])$"], userControl: Debugging)]
    public async void P5C1_三运_获取光头组合技和安全点(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        const uint FRONT_FIRST = 31643, SIDE_FIRST = 31644;
        if (!await WaitUntilConditions([() => _top.P5C.男女人组合技记录完毕])) return;
        lock (_top.P5C.组合技记录)
        {
            if (_top.P5C.组合技记录.Count >= 6) return;
            // region已无所谓，随便取两个0~3以外的值
            var firstRoundSkillId = ev.ActionId == FRONT_FIRST ? 17 : 16;
            var secondRoundSkillId = ev.ActionId == FRONT_FIRST ? 16 : 17;
            _top.P5C.组合技记录.TryAdd(10, (firstRoundSkillId, true));
            _top.P5C.组合技记录.TryAdd(11, (secondRoundSkillId, false));
            sa.DebugMsg($"光头的第一轮技能Id：{firstRoundSkillId}");

            if (_top.P5C.组合技记录.Count != 6) return;
            _top.P5C.FindComboAttackSafePoint(sa);
            sa.DebugMsg($"组合技安全区地点为：{_top.P5C.组合技安全区[0]}, {_top.P5C.组合技安全区[1]}");

            _top.P5C.男女人组合技记录完毕 = false;
            _top.P5C.组合技安全区记录完毕 = true;
        }
    }

    [ScriptMethod(name: "*P5C1_三运_出现的男女人与光头缩小", eventType: EventTypeEnum.PlayActionTimeline,
        eventCondition: ["Id:7747", "SourceDataId:regex:^(15721|15722|14669)$"], userControl: true)]
    public void P5C1_三运_出现的男女人与光头缩小(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        if (!SpecialMode) return;
        var obj = sa.GetById(ev.SourceId);
        sa.ScaleModify(obj, 0.4f);
    }

    [ScriptMethod(name: "P5C1_三运_组合技攻击范围绘图", eventType: EventTypeEnum.StartCasting,
        eventCondition: ["ActionId:regex:^(3164[34])$"], userControl: true)]
    public async void P5C1_三运_组合技攻击范围绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        if (!await WaitUntilConditions([() => _top.P5C.组合技安全区记录完毕])) return;

        foreach (var (region, (skillId, isFirstRound)) in _top.P5C.组合技记录)
            DrawComboSkillAttackRange(sa, region, skillId, isFirstRound, "第一轮");

        if (!await WaitUntilConditions([() => _top.P5C.第一段组合技结束], timeoutMs: 12000)) return;
        if (_top.当前阶段 != 5.3) return;
        sa.Method.RemoveDraw($"P5C1_三运_组合技攻击范围绘图_第一轮.*");

        foreach (var (region, (skillId, isFirstRound)) in _top.P5C.组合技记录)
            DrawComboSkillAttackRange(sa, region, skillId, !isFirstRound, "第二轮");

        return;

        void DrawComboSkillAttackRange(ScriptAccessory sa, int region, int skillId, bool draw, string prefix)
        {
            if (!draw) return;
            var skillType = skillId / 4;

            Vector3 ownerPos;
            float rotation;
            if (region < 4)
            {
                ownerPos = new Vector3(100, 0, 110).RotateAndExtend(Center, (45f + 90f * region).DegToRad());
                rotation = (225f + 90f * region).DegToRad();
            }
            else
            {
                ownerPos = new Vector3(100, 0, 100);
                rotation = skillId == 16 ? 90f.DegToRad() : 0f;
            }

            // skillType
            const int CHARIOT = 0, DONUT = 1, CROSS = 2, HOTWING = 3, FAN = 4;
            switch (skillType)
            {
                case DONUT:
                    sa.DrawDonut(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_男月环", 40, 10, sa.Data.DefaultDangerColor);
                    break;
                case CHARIOT:
                    sa.DrawCircle(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_男钢铁", 10, sa.Data.DefaultDangerColor);
                    break;
                case CROSS:
                    var dp1 = sa.DrawRect(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_女十字1", rotation, 10, 60, sa.Data.DefaultDangerColor, draw: false);
                    var dp2 = sa.DrawRect(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_女十字2", rotation + float.Pi / 2, 10, 60, sa.Data.DefaultDangerColor, draw: false);
                    sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp1);
                    sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Straight, dp2);
                    break;
                case HOTWING:
                    var dp3 = sa.DrawDonut(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_女辣翅", 60, 8, sa.Data.DefaultDangerColor, draw: false);
                    dp3.Rotation = rotation;
                    sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.HotWing, dp3);
                    break;
                case FAN:
                    sa.DrawFan(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_光头刀1", 120f.DegToRad(), rotation, 20f, 0f, sa.Data.DefaultDangerColor);
                    sa.DrawFan(ownerPos, 0, 12000, $"P5C1_三运_组合技攻击范围绘图_{prefix}_光头刀2", 120f.DegToRad(), rotation + 180f.DegToRad(), 20f, 0f, sa.Data.DefaultDangerColor);
                    break;
            }
        }
    }

    [ScriptMethod(name: "P5C1_三运_安全点指路", eventType: EventTypeEnum.StartCasting,
        eventCondition: ["ActionId:regex:^(3164[34])$"], userControl: true)]
    public async void P5C1_三运_安全点指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        if (!await WaitUntilConditions([() => _top.P5C.组合技安全区记录完毕])) return;
        var (safePos1, hintString1) = GetSafePosOfComboSkill(_top.P5C.组合技安全区[0]);
        var (safePos2, hintString2) = GetSafePosOfComboSkill(_top.P5C.组合技安全区[1]);
        sa.Method.TextInfo($"{hintString1} -> {hintString2}", 4500, true);

        sa.DrawGuidance(safePos1, 0, 12000, $"P5C1_三运_安全点指路1", sa.Data.DefaultSafeColor);
        sa.DrawGuidance(safePos1, safePos2, 0, 12000, $"P5C1_三运_安全点指路1预备", sa.Data.DefaultDangerColor);

        if (!await WaitUntilConditions([() => _top.P5C.第一段组合技结束], timeoutMs: 12000)) return;
        if (_top.当前阶段 != 5.3) return;
        sa.Method.RemoveDraw($"P5C1_三运_安全点指路1.*");
        sa.DrawGuidance(safePos2, 0, 12000, $"P5C1_三运_安全点指路2", sa.Data.DefaultSafeColor);

        (Vector3, string) GetSafePosOfComboSkill(int safePosIdx)
        {
            var rotation = safePosIdx % 4 * 90f.DegToRad();
            var distance = (safePosIdx / 4) switch
            {
                0 => 4.5f,
                1 => 12f,
                2 => 19f,
                _ => 0,
            };

            var markHint = (safePosIdx % 4) switch
            {
                0 => "C",
                1 => "B",
                2 => "A",
                _ => "D",
            };

            var distanceHint = (safePosIdx / 4) switch
            {
                0 => "近",
                1 => "中",
                _ => "远",
            };

            var hintString = $"{markHint}{distanceHint}";
            return (new Vector3(100, 0, 100 + distance).RotateAndExtend(Center, rotation), hintString);
        }
    }

    [ScriptMethod(name: "P5C1_三运_第一段组合技结束", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3152[56])$"], userControl: Debugging)]
    public void P5C1_三运_第一段组合技结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        _top.P5C.第一段组合技结束 = true;
    }

    [ScriptMethod(name: "P5C1_三运_前半运动会组合技结束", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3160[78])$"], userControl: Debugging)]
    public void P5C1_三运_前半运动会组合技结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.3) return;
        sa.Method.RemoveDraw($"P5C1_三运.*");
        _top.P5C.第一段组合技结束 = false;
        _top.P5C.组合技安全区记录完毕 = false;
        _top.当前阶段 = 5.35;
    }

    [ScriptMethod(name: "———————— 《P5C2 三传》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5C2_三传_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5C2_三传_分P", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: Debugging)]
    public void P5B2_三传_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 5.35;
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P5C2_三传_获取三传头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1234679]|10)$"],
        userControl: Debugging)]
    public void P5C2_三传_获取三传头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Omega)) return;
            RecordOmega(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordOmega(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击1234、锁链12、禁止12
        if (_top.当前阶段 != 5.35) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x06 => 100,   // 锁链1
                0x07 => 110,   // 锁链2
                0x09 => 200,   // 禁止1
                0x10 => 210,   // 禁止2
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P5C2_三传_获取三传头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P5C.三传头标记录完毕 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P5C2_三传_光头扫描范围", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[89])$"],
        userControl: true)]
    public async void P5C2_三传_光头扫描范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.35) return;
        if (!await WaitUntilConditions([() => _top.P5C.三传头标记录完毕], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 5.35) return;
        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        var isSafe = myPriValRank >= 6;
        const uint CANNON_LEFT = 31639, CANNON_RIGHT = 31638;
        var rotation = (ev.ActionId == CANNON_RIGHT ? 90f : -90f).DegToRad();
        sa.DrawFan(Center, 0, 10000, $"P5C2_三传_光头扫描范围", float.Pi, rotation, 40, 0, (isSafe) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P5C2_三传_指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(3163[89])$"],
        userControl: true)]
    public async void P5C2_三传_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.35) return;
        if (!await WaitUntilConditions([() => _top.P5C.三传头标记录完毕], timeoutMs: 10000)) return;
        if (_top.当前阶段 != 5.35) return;

        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        const int ATK1 = 0, ATK2 = 1, ATK3 = 2, ATK4 = 3;
        const int BIND1 = 4, BIND2 = 5, STOP1 = 6, STOP2 = 7;

        // 以欧米茄打上侧为准
        var safePos = myPriValRank switch
        {
            ATK1 => new Vector3(80.5f, 0, 100.5f),
            ATK2 => new Vector3(119.5f, 0, 100.5f),
            ATK3 => new Vector3(102f, 0, 111f),
            ATK4 => new Vector3(105.26f, 0f, 118.26f),
            BIND1 => new Vector3(90f, 0f, 100.5f),
            BIND2 => new Vector3(94.74f, 0f, 118.26f),
            STOP1 => new Vector3(90.8f, 0f, 90.8f),
            STOP2 => new Vector3(109.2f, 0f, 90.8f),
        };

        const uint CANNON_LEFT = 31639, CANNON_RIGHT = 31638;
        var rotation = (ev.ActionId == CANNON_LEFT ? 90f : -90f).DegToRad();
        safePos = safePos.RotateAndExtend(Center, rotation);
        sa.DrawGuidance(safePos, 0, 10000, $"P5C2_三传_指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5C2_三传_欧米茄扫描结束三传结束", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3163[89])$"],
        userControl: Debugging)]
    public void P5C3_三传_欧米茄扫描结束三传结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.35) return;
        _top.P5C.三传头标记录完毕 = false;
        sa.Method.RemoveDraw($"P5C2_三传.*");
        _pd.Init("P5四传");
        _top.当前阶段 = 5.38;
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "———————— 《P5C3 四传》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P5C3_四传_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P5C3_四传_获取四传头标", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1234679]|10)$"],
        userControl: Debugging)]
    public void P5C3_四传_获取四传头标(Event ev, ScriptAccessory sa)
    {
        lock (_stateLock)
        {
            if (MlmOwns(MlmPhase.Omega)) return;
            RecordOmegaWorld(sa, ev.Id0(), (uint)ev.TargetId);
        }
    }

    private void RecordOmegaWorld(ScriptAccessory sa, uint mark, uint target)
    {
        // 取攻击1234、锁链12、禁止12
        if (_top.当前阶段 != 5.38) return;

        lock (_pd)
        {
            var tidx = sa.GetPlayerIdIndex(target);
            if (tidx < 0 || tidx >= 8) return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            sa.DebugMsg($"检测到{targetJob} 被标 ev.Id {mark}");
            _pd.AddActionCount();
            var pdVal = mark switch
            {
                0x01 => 10,    // 攻击1
                0x02 => 20,    // 攻击2
                0x03 => 30,    // 攻击3
                0x04 => 40,    // 攻击4
                0x06 => 100,   // 锁链1
                0x07 => 110,   // 锁链2
                0x09 => 200,   // 禁止1
                0x10 => 210,   // 禁止2
                _ => 0
            };
            _pd.AddPriority(tidx, pdVal);
            if (_pd.ActionCount != 8) return;
            sa.DebugMsg($"P5C3_四传_获取四传头标：头标记录完毕");
            sa.DebugMsg($"{_pd.ShowPriorities()}");
            _top.P5C.四传头标记录完毕 = true;   // 头标记录
        }
    }

    [ScriptMethod(name: "P5C3_四传_蟑螂方位记录", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:32374"], userControl: Debugging)]
    public void P5C3_四传_蟑螂方位记录(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.38) return;

        _top.P5C.蟑螂Id = ev.SourceId;
        _top.P5C.蟑螂方位 = ev.SourcePosition.GetRadian(Center).RadianToRegion(4, isDiagDiv: true);
        sa.DebugMsg($"P5C3_四传_蟑螂方位记录：{_top.P5C.蟑螂方位} / 4");
        _top.P5C.蟑螂方位记录完毕 = true;
    }

    [ScriptMethod(name: "P5C3_四传_指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:32374"], userControl: true)]
    public async void P5C3_四传_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.38) return;

        if (!await WaitUntilConditions([
            () => _top.P5C.蟑螂方位记录完毕,
            () => _top.P5C.四传头标记录完毕
        ])) return;

        var myPriValRank = _pd.GetRankOfKey(sa.GetMyIndex());
        const int ATK1 = 0, ATK2 = 1, ATK3 = 2, ATK4 = 3;
        const int BIND1 = 4, BIND2 = 5, STOP1 = 6, STOP2 = 7;

        // 以蟑螂方位在南为准
        var myBasePos = myPriValRank switch
        {
            ATK1 => new Vector3(119.5f, 0, 100f),
            ATK2 => new Vector3(80.5f, 0, 100f),
            ATK3 => new Vector3(98f, 0, 89f),
            ATK4 => new Vector3(94.74f, 0f, 81.74f),
            BIND1 => new Vector3(110f, 0f, 100f),
            BIND2 => new Vector3(105.26f, 0f, 81.74f),
            STOP1 => new Vector3(110.3f, 0f, 116.5f),
            STOP2 => new Vector3(89.7f, 0f, 116.5f),
        };

        var safePos = myBasePos.RotateAndExtend(Center, _top.P5C.蟑螂方位 * 90f.DegToRad());
        sa.DrawGuidance(safePos, 0, 10000, $"P5C3_四传_指路", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P5C3_四传_结束", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:32374"],
        userControl: Debugging)]
    public void P5C3_四传_结束(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.38) return;
        _top.当前阶段 = 5.39;
        _top.P5C.蟑螂方位记录完毕 = false;
        _top.P5C.四传头标记录完毕 = false;
        _top.P5C.Reset(sa);
        sa.Method.RemoveDraw($"P5.*");
    }

    [ScriptMethod(name: "P5C3_四传_接线范围", eventType: EventTypeEnum.Tether, eventCondition: ["Id:0059"],
        userControl: true)]
    public async void P5C3_四传_接线范围(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 5.38) return;
        var runId = _runId;

        if (!await WaitUntilConditions([
            () => _top.P5C.蟑螂方位记录完毕,
            () => _top.P5C.四传头标记录完毕
        ])) return;

        if (Interlocked.Exchange(ref _top.P5C.接线圈已创建, 1) != 0) return;
        var sourceId = _top.P5C.蟑螂Id;
        foreach (var member in sa.Data.PartyList)
        {
            var index = sa.GetPlayerIdIndex(member);
            if (!_pd.Entries.TryGetValue(index, out var entry) || entry.Value < 200) continue;
            sa.DrawCircle(member, 0, int.MaxValue, $"P5C3_四传_接线范围_线源{index}", 15, Vector4.Zero, update: dp =>
            {
                dp.Color = Vector4.Zero;
                if (runId != _runId || _top.当前阶段 != 5.38 || sa.GetById(member) is not IBattleChara player) return;
                var sources = sa.GetTetherSource(player, 0x59);
                if (sources.Count == 1 && sources[0] == sourceId) dp.Color = sa.Data.DefaultDangerColor;
            });
        }
    }

    #endregion 三运三传

    private class P5CStateParams
    {
        public Dictionary<int, (int, bool)> 组合技记录 = new();   // 方位、(技能类型、是不是第一轮)
        public volatile bool 男女人组合技记录完毕;
        public volatile bool 组合技安全区记录完毕;
        public volatile bool 第一段组合技结束;
        public int[] 组合技安全区 = [];

        public int 蟑螂方位 = 0;
        public ulong 蟑螂Id = 0;
        public int 接线圈已创建;
        public volatile bool 三传头标记录完毕;
        public volatile bool 四传头标记录完毕;
        public volatile bool 蟑螂方位记录完毕;


        // 0~3钢铁，4~7月环，8~11十字，12~15辣尾，16光头打左右，17光头打上下
        public Dictionary<int, List<bool>> 技能类型安全区字典 = new()    // 方位、技能类型
        {
            { 4, [true, true, false, false, true, true, false, false, false, false, false, false] },
            { 5, [false, true, true, false, false, true, true, false, false, false, false, false] },
            { 6, [false, false, true, true, false, false, true, true, false, false, false, false] },
            { 7, [true, false, false, true, true, false, false, true, false, false, false, false] },
            { 0, [false, false, true, true, false, false, true, true, true, true, true, true] },
            { 1, [true, false, false, true, true, false, false, true, true, true, true, true] },
            { 2, [true, true, false, false, true, true, false, false, true, true, true, true] },
            { 3, [false, true, true, false, false, true, true, false, true, true, true, true] },
            { 8, [false, false, false, false, false, false, true, true, false, false, true, true] },
            { 9, [false, false, false, false, true, false, false, true, true, false, false, true] },
            { 10, [false, false, false, false, true, true, false, false, true, true, false, false] },
            { 11, [false, false, false, false, false, true, true, false, false, true, true, false] },
            { 12, [true, true, true, true, false, false, false, false, false, false, false, false] },
            { 13, [true, true, true, true, false, false, false, false, false, false, false, false] },
            { 14, [true, true, true, true, false, false, false, false, false, false, false, false] },
            { 15, [true, true, true, true, false, false, false, false, false, false, false, false] },
            { 16, [true, false, true, false, true, false, true, false, true, false, true, false] },
            { 17, [false, true, false, true, false, true, false, true, false, true, false, true] }
        };
        public void Reset(ScriptAccessory sa)
        {
            蟑螂方位 = 0;
            蟑螂Id = 0;
            组合技记录 = new Dictionary<int, (int, bool)>();
            组合技安全区 = [];
        }

        public void FindComboAttackSafePoint(ScriptAccessory sa)
        {
            // 使用局部函数统一处理两轮逻辑，彻底消除重复代码
            // return (FindSafePointForRound(isFirstRound: true, sa), FindSafePointForRound(isFirstRound: false, sa));
            组合技安全区 = [FindSafePointForRound(isFirstRound: true, sa), FindSafePointForRound(isFirstRound: false, sa)];
        }

        private int FindSafePointForRound(bool isFirstRound, ScriptAccessory sa)
        {
            var roundSkills = 组合技记录.Where(kvp => kvp.Value.Item2 == isFirstRound).ToList();
            bool[] safePoints = new bool[12]; Array.Fill(safePoints, true);
            foreach (var (region, (skill, _)) in roundSkills)
            {
                sa.DebugMsg($"在方位{region}发现第{(isFirstRound ? "一" : "二")}轮技能{skill}");
                if (!技能类型安全区字典.TryGetValue(skill, out var skillSafeZones))
                {
                    sa.DebugMsg($"未知的组合技技能ID: {skill}");
                    continue;
                }
                for (int i = 0; i < 12; i++)
                    safePoints[i] &= skillSafeZones[i];
            }
            int safeIndex = Array.IndexOf(safePoints, true);
            sa.DebugMsg(safeIndex == -1
                    ? $"第{(isFirstRound ? "一" : "二")}轮未找到安全点"
                    : $"第{(isFirstRound ? "一" : "二")}轮安全点索引: {safeIndex}");

            return safeIndex;
        }
    }


    private partial class RuntimeParams
    {
        public readonly P6StateParams P6 = new();
    }

    #region P6 宇宙记忆

    [ScriptMethod(name: "———————— 《P6 宇宙记忆》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P6_普通攻击_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "*P6_欧米茄_透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31649"],
        userControl: true)]
    public void P6_欧米茄_透明化(Event ev, ScriptAccessory sa)
    {
        if (!SpecialMode) return;
        if (sa.GetById(ev.SourceId) is not { } obj) return;
        if (obj.DataId != 15725) return;
        sa.AlphaModify(obj, 0.5f);
    }

    [ScriptMethod(name: "P6_宇宙记忆_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31649"],
        userControl: Debugging)]
    public void P6_宇宙记忆_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 6;
        _top.P6.Reset(sa);
        _top.P6.BossId = ev.SourceId;
        ResetSupportUnitVisibility(sa);
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P6_普通攻击绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31649", "TargetIndex:1"],
        userControl: true)]
    public void P6_普通攻击绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 != 6) return;
        _top.P6.启用普攻提示 = true;
        P6_显示普攻范围(sa);
    }

    private void P6_显示普攻范围(ScriptAccessory sa)
    {
        if (!_top.P6.启用普攻提示) return;
        var runId = _runId;
        var bossId = _top.P6.BossId;
        var myIndex = sa.GetMyIndex();
        var safe = sa.Data.DefaultSafeColor.WithW(2f);
        var danger = sa.Data.DefaultDangerColor.WithW(2f);
        var needRetreat = false;
        var needEnmity = false;
        sa.DrawCircle(sa.Data.Me, 0, int.MaxValue, "P6_普通攻击绘图_最远", 5f, Vector4.Zero, update: dp =>
        {
            dp.Color = Vector4.Zero;
            if (runId != _runId || _top.当前阶段 < 6) return;
            var farthest = -1;
            var maxDistance = -1f;
            var party = sa.Data.PartyList;
            for (var i = 0; i < party.Count; i++)
            {
                if (sa.GetById(party[i]) is not { } member) continue;
                var distance = Vector3.DistanceSquared(member.Position, Center);
                if (distance < maxDistance) continue;
                maxDistance = distance;
                farthest = i;
            }
            if (farthest < 0) return;
            dp.Owner = party[farthest];
            dp.Color = myIndex == 1 && farthest == 1 ? safe : danger;
            if (myIndex != 1) return;
            if (farthest != 1 && !needRetreat) sa.Method.TextInfo("退到最远！", 1500, true);
            needRetreat = farthest != 1;
        });
        if (myIndex == 1)
            sa.DrawArrow(sa.Data.Me, Center, 0, int.MaxValue, "P6_普通攻击绘图_远离指示线", 180f.DegToRad(),
                1f, 1f, Vector4.Zero, byY: true, update: dp =>
                    dp.Color = runId == _runId && needRetreat ? sa.Data.DefaultSafeColor : Vector4.Zero);

        sa.DrawCircle(sa.Data.Me, 0, int.MaxValue, "P6_普通攻击绘图_一仇", 5f, Vector4.Zero, update: dp =>
        {
            dp.Color = Vector4.Zero;
            if (runId != _runId || _top.当前阶段 < 6) return;
            if (!sa.Data.EnmityList.TryGetValue(bossId, out var list) || !list.Any()) return;
            var index = sa.GetPlayerIdIndex((uint)list[0]);
            if (index < 0) return;
            dp.Owner = sa.Data.PartyList[index];
            dp.Color = myIndex == 0 && index == 0 ? safe : danger;
            if (myIndex != 0) return;
            if (index != 0 && !needEnmity) sa.Method.TextInfo("建立一仇！", 1500, true);
            needEnmity = index != 0;
        });
    }

    [ScriptMethod(name: "P6_宇宙龙炎_绘图", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31654"],
        userControl: true)]
    public async void P6_宇宙龙炎_绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!await WaitUntilConditions([() => _top.P6.宇宙龙炎绘图开启], timeoutMs: 20000)) return;

        var sid = ev.SourceId;
        var myIndex = sa.GetMyIndex();
        var isTank = myIndex <= 1;
        var dp1 = sa.DrawDonut(sid, 0, 10000, $"P6_宇宙龙炎_绘图1", 8f, 7.7f, (isTank) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
        dp1.Color = isTank ? sa.Data.DefaultSafeColor.WithW(5f) : sa.Data.DefaultDangerColor.WithW(5f);
        dp1.SetDistanceOrder(true, true, 1);
        var dp2 = sa.DrawDonut(sid, 0, 10000, $"P6_宇宙龙炎_绘图2", 8f, 7.7f, (isTank) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
        dp2.Color = isTank ? sa.Data.DefaultSafeColor.WithW(5f) : sa.Data.DefaultDangerColor.WithW(5f);
        dp2.SetDistanceOrder(true, true, 2);
        var dp3 = sa.DrawDonut(sid, 0, 10000, $"P6_宇宙龙炎_绘图3", 6f, 5.7f, (!isTank) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
        dp3.Color = !isTank ? sa.Data.DefaultSafeColor.WithW(5f) : sa.Data.DefaultDangerColor.WithW(5f);
        dp3.SetDistanceOrder(true, true, 3);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp1);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp2);
        sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp3);
    }

    [ScriptMethod(name: "P6_宇宙龙炎_绘图删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31655"],
        userControl: Debugging, suppress: 500)]
    public void P6A_宇宙龙炎_绘图删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.Method.RemoveDraw($"P6.*");

        switch (_top.当前阶段)
        {
            case 6.1:
                _top.P6.ResetCosmoArrow(sa);
                break;
            case 6.2:
                _top.P6.ResetUnlimitedWaveCannon();
                _top.P6.ResetSpreadWaveCannon();
                break;
        }

        P6_显示普攻范围(sa);
        _top.P6.宇宙龙炎绘图开启 = false;
    }

    [ScriptMethod(name: "P6_波动炮_分摊位置绘图", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31657"],
        userControl: true)]
    public async void P6_波动炮_分摊位置绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!await WaitUntilConditions([() => _top.P6.波动炮分摊绘图开启], timeoutMs: 20000)) return;
        var isTank = sa.GetMyIndex() <= 1;
        var stackPos = new Vector3(100, 0, isTank ? 103 : 109);
        sa.DrawGuidance(stackPos, 0, 10000, $"P6_波动炮_分摊位置绘图", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P6_波动炮_八方攻击计数", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31659"],
        userControl: Debugging, suppress: 500)]
    public void P6_波动炮_八方攻击计数(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.P6.波动炮判定次数++;
        if (_top.P6.波动炮判定次数 < 2) return;
        sa.Method.RemoveDraw($"P6_波动炮_八方指路.*");
        sa.Method.RemoveDraw($"P6_波动炮_指引线.*");
        _top.P6.波动炮分摊绘图开启 = true;
    }

    [ScriptMethod(name: "P6_波动炮_分摊绘图删除", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31658"],
        userControl: Debugging, suppress: 500)]
    public void P6_波动炮_分摊绘图删除(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.Method.RemoveDraw($".*");
        switch (_top.当前阶段)
        {
            case 6.1:
                _top.P6.ResetUnlimitedWaveCannon();
                _top.P6.ResetSpreadWaveCannon();
                break;
            case 6.2:
                _top.P6.ResetCosmoArrow(sa);
                break;
        }
        P6_显示普攻范围(sa);
        _top.P6.波动炮八方绘图开启 = false;
        _top.P6.波动炮分摊绘图开启 = false;
    }

    #endregion 宇宙记忆

    #region P6A 宇宙天箭

    [ScriptMethod(name: "———————— 《P6A 宇宙天箭》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P6A_宇宙天箭_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P6A_宇宙天箭_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31650"],
        userControl: Debugging)]
    public void P6A_宇宙天箭_分P(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.当前阶段 = _top.当前阶段 == 6.1 ? 6.2 : 6.1;
        sa.DebugMsg($"当前阶段为：{_top.当前阶段} 宇宙天箭");
        _top.P6.ResetAutoAttack(sa, false);
        _top.P6.宇宙天箭读条开始 = true;
    }

    [ScriptMethod(name: "P6A_宇宙天箭_类型判断", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31651"],
        userControl: Debugging, suppress: 1000)]
    public async void P6A_宇宙天箭_类型判断(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;

        if (!await WaitUntilConditions([() => _top.P6.宇宙天箭读条开始])) return;
        if (_top.P6.宇宙天箭类型判断完毕) return;

        var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(8, isDiagDiv: true);
        _top.P6.宇宙天箭是内天箭 = region % 2 == 0;
        _top.P6.宇宙天箭类型判断完毕 = true;
        sa.DebugMsg($"P6A_宇宙天箭_类型判断：阶段 {_top.当前阶段} 的宇宙天箭，类型为 {(_top.P6.宇宙天箭是内天箭 ? "内" : "外")} 天箭");
    }

    [ScriptMethod(name: "P6A_宇宙天箭_读条完毕", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31650"],
        userControl: Debugging)]
    public void P6A_宇宙天箭_读条完毕(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.P6.宇宙天箭读条开始 = false;
    }

    [ScriptMethod(name: "*P6A_宇宙天箭_屏蔽特效", eventType: EventTypeEnum.ActionEffect,
        eventCondition: ["ActionId:regex:^(3165[12])$", "TargetIndex:1"], userControl: true)]
    public void P6A_宇宙天箭_屏蔽特效(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!SpecialMode) return;
        if (_top.P6.宇宙天箭判定次数 > 4) return;
        sa.WriteVisible(sa.GetById(ev.SourceId), false);
    }

    [ScriptMethod(name: "P6A_宇宙天箭_判定次数增加", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(3165[12])$"],
        userControl: Debugging, suppress: 500)]
    public void P6A_宇宙天箭_判定次数增加(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.P6.宇宙天箭判定次数++;
        if (_top.P6.宇宙天箭判定次数 == 6)
            sa.Method.RemoveDraw("P6A_宇宙天箭_指路_预备.*");
        else if (_top.P6.宇宙天箭判定次数 >= 7)
            sa.Method.RemoveDraw("P6A_宇宙天箭_指路_.*");
        switch (_top.当前阶段)
        {
            case 6.1 when _top.P6.宇宙天箭判定次数 == 7:
                _top.P6.宇宙龙炎绘图开启 = true;
                if (!SpecialMode) return;
                ResetSupportUnitVisibility(sa);
                break;
            case 6.2 when _top.P6.宇宙天箭判定次数 == 5:
                _top.P6.波动炮八方绘图开启 = true;
                if (!SpecialMode) return;
                ResetSupportUnitVisibility(sa);
                break;
        }
    }

    [ScriptMethod(name: "P6A_宇宙天箭_绘图", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31650"],
        userControl: true)]
    public void P6A_宇宙天箭_绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        var runId = _runId;
        int[] inner = [0, 12, 60, 195, 3, 12, 48, 192];
        int[] outer = [0, 12, 15, 51, 204, 48, 192];
        for (var i = 0; i < 8; i++)
        {
            var mask = 1 << i;
            var offset = (2.5f + i / 2 * 5) * (i % 2 == 0 ? -1 : 1);
            var name = $"P6A_宇宙天箭_绘图_{i}";
            sa.DrawRect(new Vector3(80, 0, 100 + offset), 0, int.MaxValue, name + "_横",
                90f.DegToRad(), 0, 0, sa.Data.DefaultDangerColor, update: Update);
            sa.DrawRect(new Vector3(100 + offset, 0, 80), 0, int.MaxValue, name + "_纵",
                0, 0, 0, sa.Data.DefaultDangerColor, update: Update);

            void Update(DrawProperties dp)
            {
                dp.Scale = Vector2.Zero;
                if (runId != _runId || !_top.P6.宇宙天箭类型判断完毕) return;
                var patterns = _top.P6.宇宙天箭是内天箭 ? inner : outer;
                var step = _top.P6.宇宙天箭判定次数;
                if (step < patterns.Length && (patterns[step] & mask) != 0)
                    dp.Scale = new Vector2(5, 60);
            }
        }
    }

    [ScriptMethod(name: "P6A_宇宙天箭_指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31650"],
        userControl: true)]
    public async void P6A_宇宙天箭_指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        var runId = _runId;
        if (!await WaitUntilConditions([() => _top.P6.宇宙天箭类型判断完毕])) return;
        if (runId != _runId || _top.当前阶段 < 6) return;

        // 以右下为基准
        int[][] 天箭指路图案 =
        [
            [33, 11, 11, 55, 55, 55, 33],   // 内天箭指路图案DPS
            [33, 55, 55, 33, 55, 33, 33],   // 外天箭指路图案DPS
            [33, 11, 11, 33, 53, 88, 38],   // 内天箭指路图案TN
            [33, 55, 55, 33, 88, 38, 38]    // 外天箭指路图案TN
        ];
        var myIndex = sa.GetMyIndex();
        if (myIndex is < 0 or > 7) return;

        for (int i = 0; i < Math.Min(8, sa.Data.PartyList.Count); i++)
        {
            if (!Debugging && i != myIndex) continue;
            var idx = i;
            var owner = sa.Data.PartyList[idx];
            sa.DrawGuidance(owner, Center, 0, int.MaxValue, $"P6A_宇宙天箭_指路_当前_{idx}", sa.Data.DefaultSafeColor, update: dp => Update(dp, idx, false));
            sa.DrawGuidance(Center, Center, 0, int.MaxValue, $"P6A_宇宙天箭_指路_预备_{idx}", sa.Data.DefaultDangerColor, update: dp => Update(dp, idx, true));
        }

        void Update(DrawProperties dp, int playerIndex, bool preview)
        {
            if (runId != _runId || !_top.P6.宇宙天箭类型判断完毕) return;
            int cosmoArrowGuidanceIdx, myRotation;

            bool isFirstCosmoArrow = _top.当前阶段 == 6.1;
            if (isFirstCosmoArrow)
            {
                (cosmoArrowGuidanceIdx, myRotation) = playerIndex switch
                {
                    0 => (2, 2),
                    1 => (0, 0),
                    _ => (0, 3)
                };
            }
            else
            {
                (cosmoArrowGuidanceIdx, myRotation) = playerIndex switch
                {
                    0 => (2, 2),     // MT左上正上
                    1 => (2, 1),     // ST右上正右
                    2 => (2, 3),     // H1左下正左
                    3 => (2, 0),     // H2右下正下
                    4 => (0, 3),     // D1左下
                    5 => (0, 0),     // D2右下
                    6 => (0, 2),     // D3左上
                    7 => (0, 1)      // D4右上
                };
            }
            cosmoArrowGuidanceIdx += _top.P6.宇宙天箭是内天箭 ? 0 : 1;
            var cosmoArrowGuidance = 天箭指路图案[cosmoArrowGuidanceIdx];
            var step = _top.P6.宇宙天箭判定次数;
            if (step >= cosmoArrowGuidance.Length) return;
            var current = GetGuidancePos(cosmoArrowGuidance[step], myRotation);
            if (preview)
            {
                if (step + 1 >= cosmoArrowGuidance.Length) return;
                dp.Position = current;
                dp.TargetPosition = GetGuidancePos(cosmoArrowGuidance[step + 1], myRotation);
            }
            else
            {
                dp.TargetPosition = current;
            }
        }
        Vector3 GetGuidancePos(int gd, int rot)
        {
            var (digitX, digitZ) = (gd.GetDecimalDigit(0), gd.GetDecimalDigit(1));
            var biasX = digitX == 8 ? 0f : (2.5f + (digitX / 2) * 5) * (digitX % 2 == 0 ? -1 : 1);
            var biasZ = digitZ == 8 ? 13f : (2.5f + (digitZ / 2) * 5) * (digitZ % 2 == 0 ? -1 : 1);
            Vector3 guidancePos = new Vector3(100 + biasX, 0, 100 + biasZ).RotateAndExtend(Center, rot * 90f.DegToRad());
            return guidancePos;
        }
    }

    #endregion 宇宙天箭

    #region P6B 解限波动炮

    [ScriptMethod(name: "———————— 《P6B 解限波动炮》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P6B_解限波动炮_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P6B_解限波动炮_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31660"],
        userControl: Debugging)]
    public void P6B_解限波动炮_分P(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.DebugMsg($"当前阶段为：{_top.当前阶段} 解限波动炮");
        _top.P6.ResetAutoAttack(sa, false);
    }

    [ScriptMethod(name: "P6B_解限波动炮_指路场中", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31660"],
        userControl: true)]
    public void P6B_解限波动炮_指路场中(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.DrawGuidance(Center, 0, 10000, $"P6A_解限波动炮_指路场中", sa.Data.DefaultSafeColor);
    }

    [ScriptMethod(name: "P6B_解限波动炮_计算跑动方向", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31661"],
        userControl: Debugging)]
    public void P6B_解限波动炮_计算跑动方向(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        var region = ev.SourcePosition.GetRadian(Center).RadianToRegion(8, isDiagDiv: true);
        if (_top.P6.解限波动炮第一炮方位 == -1)
        {
            _top.P6.解限波动炮第一炮方位 = region;
        }
        else if (!_top.P6.解限波动炮方向判断完毕)
        {
            var diff = _top.P6.解限波动炮第一炮方位 - region;
            _top.P6.解限波动炮是顺时针 = diff is 1 or -7;
            _top.P6.解限波动炮方向判断完毕 = true;
            _top.P6.解限波动炮跑动方向绘图 = true;
        }
    }

    [ScriptMethod(name: "P6B_解限波动炮_跑动方向绘图", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31660"],
        userControl: true)]
    public async void P6B_解限波动炮_跑动方向绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!await WaitUntilConditions([() => _top.P6.解限波动炮跑动方向绘图], timeoutMs: 10000)) return;
        DrawCannonRoute(false);
        if (!await WaitUntilConditions([() => _top.P6.脚下出现黄圈], timeoutMs: 20000)) return;
        DrawCannonRoute(true);
        if (_top.当前阶段 == 6.1)  // 跟八方波动炮
        {
            if (!await WaitUntilConditions([() => _top.P6.波动炮八方绘图开启], timeoutMs: 20000)) return;
            sa.Method.RemoveDraw($"P6B_解限波动炮_跑动方向绘图.*");

            List<int> partySpreadRegion = [4, 2, 6, 0, 7, 1, 5, 3];
            var pos = new Vector3(100, 0, 114f).RotateAndExtend(Center, partySpreadRegion[sa.GetMyIndex()] * 45f.DegToRad());
            sa.DrawGuidance(pos, 0, 20000, $"P6_波动炮_八方指路", sa.Data.DefaultSafeColor);
            for (int i = 0; i < 8; i++)
            {
                var dp = sa.DrawLine(Center, 0, 0, 20000, $"P6_波动炮_指引线{i}", partySpreadRegion[i] * 45f.DegToRad(), 40f, 20f, sa.Data.DefaultDangerColor, draw: false);
                dp.Color = i switch
                {
                    0 or 1 => new Vector4(0.1f, 0.1f, 1, 1),
                    2 or 3 => new Vector4(0.1f, 1f, 0.1f, 1),
                    _ => new Vector4(1, 0.1f, 0.1f, 1),
                };
                sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp);
            }
        }

        void DrawCannonRoute(bool isSafe)
        {
            var isCw = _top.P6.解限波动炮是顺时针;
            var startRegion = (_top.P6.解限波动炮第一炮方位 + (isCw ? 1 : -1) + 8) % 8;
            var startDonutRad = (_top.P6.解限波动炮第一炮方位 * 45f).DegToRad();
            var startLineRad = (startRegion * 45f).DegToRad() + (isCw ? 22.5f : -22.5f).DegToRad();

            sa.DebugMsg($"开始画波动炮路径，isCW {isCw}，startRegion {startRegion}，startDonutRad {startDonutRad.RadToDeg()}，startLineRad {startLineRad.RadToDeg()}");

            var dp1 = sa.DrawRect(Center, 0, 0, 20000, $"P6B_解限波动炮_跑动方向绘图_直线_{isSafe}",
                startLineRad, 2f, 15f, (isSafe) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
            var dp2 = sa.DrawFan(Center, 0, 0, 20000, $"P6B_解限波动炮_跑动方向绘图_路径_{isSafe}",
                135f.DegToRad(), startDonutRad, 15f, 13f, (isSafe) ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
            dp1.Color = dp1.Color.WithW(3f);
            dp2.Color = dp2.Color.WithW(3f);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Rect, dp1);
            sa.Method.SendDraw(DrawModeEnum.Default, DrawTypeEnum.Donut, dp2);

            sa.Method.RemoveDraw($"P6B_解限波动炮_跑动方向绘图_路径_{!isSafe}");
            sa.Method.RemoveDraw($"P6B_解限波动炮_跑动方向绘图_直线_{!isSafe}");
        }
    }

    [ScriptMethod(name: "P6B_解限波动炮_脚底黄圈", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31663"],
        userControl: Debugging, suppress: 500)]
    public void P6B_解限波动炮_脚底黄圈(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.P6.玩家脚下黄圈轮数++;
        switch (_top.P6.玩家脚下黄圈轮数)
        {
            case 1:
                _top.P6.脚下出现黄圈 = true;
                sa.Method.RemoveDraw($"P6A_解限波动炮_指路场中");
                break;
            case 4:
                _top.P6.脚下出现黄圈 = false;
                _top.P6.解限波动炮跑动方向绘图 = false;
                break;
        }

        switch (_top.当前阶段)
        {
            case 6.1 when _top.P6.玩家脚下黄圈轮数 == 5:
                _top.P6.波动炮八方绘图开启 = true;
                break;
            case 6.2 when _top.P6.玩家脚下黄圈轮数 == 6:
                _top.P6.宇宙龙炎绘图开启 = true;
                break;
        }
    }

    #endregion 解限波动炮

    #region P6C 宇宙流星

    [ScriptMethod(name: "———————— 《P6C 宇宙流星》 ————————", eventType: EventTypeEnum.NpcYell, eventCondition: ["HelloayaWorld:asdf"],
        userControl: true)]
    public void P6C_宇宙流星_分割线(Event ev, ScriptAccessory sa)
    {
    }

    [ScriptMethod(name: "P6C_宇宙流星_分P", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31664"],
        userControl: Debugging)]
    public void P6C_宇宙流星_分P(Event ev, ScriptAccessory sa)
    {
        _top.当前阶段 = 6.3;
        _top.P6.ResetAutoAttack(sa, true);
        sa.DebugMsg($"当前阶段为：{_top.当前阶段}");
    }

    [ScriptMethod(name: "P6C_宇宙流星_指路场中与后续八方", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31664"],
        userControl: true)]
    public void P6C_宇宙流星_指路场中与后续八方(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.DrawGuidance(Center, 0, 10000, $"P6C_宇宙流星_指路场中与后续八方", sa.Data.DefaultSafeColor);
        List<int> partySpreadRegion = [5, 2, 6, 0, 7, 1, 4, 3];
        var pos = new Vector3(100, 0, 114f).RotateAndExtend(Center, partySpreadRegion[sa.GetMyIndex()] * 45f.DegToRad());
        sa.DrawGuidance(Center, pos, 0, 20000, $"P6C_宇宙流星_指路场中与后续八方", sa.Data.DefaultDangerColor);
    }

    [ScriptMethod(name: "P6C_宇宙流星_删除场中指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31666"],
        userControl: Debugging, suppress: 500)]
    public void P6C_宇宙流星_删除场中指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.Method.RemoveDraw($"P6C_宇宙流星_指路场中与后续八方");
    }

    [ScriptMethod(name: "P6C_宇宙流星_八方指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:31666"],
        userControl: true, suppress: 500)]
    public void P6C_宇宙流星_八方指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        List<int> partySpreadRegion = [5, 2, 6, 0, 7, 1, 4, 3];
        var pos = new Vector3(100, 0, 114f).RotateAndExtend(Center, partySpreadRegion[sa.GetMyIndex()] * 45f.DegToRad());
        sa.DrawGuidance(pos, 0, 20000, $"P6C_宇宙流星_八方指路", sa.Data.DefaultSafeColor);
        for (int i = 0; i < 8; i++)
        {
            var dp = sa.DrawLine(Center, 0, 0, 20000, $"P6C_宇宙流星_指引线{i}", partySpreadRegion[i] * 45f.DegToRad(), 40f, 20f, sa.Data.DefaultDangerColor, draw: false);
            dp.Color = i switch
            {
                0 or 1 => new Vector4(0.1f, 0.1f, 1, 1),
                2 or 3 => new Vector4(0.1f, 1f, 0.1f, 1),
                _ => new Vector4(1, 0.1f, 0.1f, 1),
            };
            sa.Method.SendDraw(DrawModeEnum.Vfx, DrawTypeEnum.Line, dp);
        }
    }

    [ScriptMethod(name: "P6C_宇宙流星_删除八方指路与指引线", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:32699"],
        userControl: Debugging, suppress: 500)]
    public void P6C_宇宙流星_删除八方指路与指引线(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        sa.Method.RemoveDraw($"P6C_宇宙流星_八方指路");
        sa.Method.RemoveDraw($"P6C_宇宙流星_指引线.*");
    }

    [ScriptMethod(name: "P6C_宇宙流星_陨石目标收集", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:015A"],
        userControl: Debugging)]
    public void P6C_宇宙流星_陨石目标收集(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        lock (_top.P6.陨石目标)
        {
            _top.P6.陨石目标.Add(sa.GetPlayerIdIndex((uint)ev.TargetId));
            if (_top.P6.陨石目标.Count < 3) return;
            _top.P6.陨石目标收集完毕 = true;
        }
    }

    [ScriptMethod(name: "P6C_宇宙流星_陨石目标连线", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:015A"],
        userControl: Debugging, suppress: 500)]
    public async void P6C_宇宙流星_陨石目标连线(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!await WaitUntilConditions([() => _top.P6.陨石目标收集完毕])) return;

        var dp1 = sa.DrawGuidance(sa.Data.PartyList[_top.P6.陨石目标[0]], sa.Data.PartyList[_top.P6.陨石目标[1]],
            0, 10000, $"P6C_宇宙流星_陨石目标连线与指路01", sa.Data.DefaultSafeColor, draw: false);
        var dp2 = sa.DrawGuidance(sa.Data.PartyList[_top.P6.陨石目标[1]], sa.Data.PartyList[_top.P6.陨石目标[2]],
            0, 10000, $"P6C_宇宙流星_陨石目标连线与指路12", sa.Data.DefaultSafeColor, draw: false);
        var dp3 = sa.DrawGuidance(sa.Data.PartyList[_top.P6.陨石目标[2]], sa.Data.PartyList[_top.P6.陨石目标[0]],
            0, 10000, $"P6C_宇宙流星_陨石目标连线与指路20", sa.Data.DefaultSafeColor, draw: false);
        dp1.Color = new Vector4(0f, 0f, 0f, 3f);
        dp2.Color = new Vector4(0f, 0f, 0f, 3f);
        dp3.Color = new Vector4(0f, 0f, 0f, 3f);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp1);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp2);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp3);
        dp1.Color = new Vector4(1f, 1f, 0f, 1f);
        dp2.Color = new Vector4(1f, 1f, 0f, 1f);
        dp3.Color = new Vector4(1f, 1f, 0f, 1f);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp1);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp2);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Line, dp3);
    }

    [ScriptMethod(name: "P6C_宇宙流星_陨石指路", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:015A"],
        userControl: Debugging, suppress: 500)]
    public async void P6C_宇宙流星_陨石指路(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        if (!await WaitUntilConditions([() => _top.P6.陨石目标收集完毕])) return;

        // 人群安全区
        var crowdSafeRegion = _top.P6.陨石目标.Contains(6) ? 0 : 2;

        if (_top.P6.陨石目标.Contains(sa.GetMyIndex()))
        {
            // 陨石目标包含自身，则画危险区与指引线

            sa.DrawFan(Center, 0, 20000, $"P6C_宇宙流星_人群安全区示意",
                150f.DegToRad(), crowdSafeRegion * 90f.DegToRad(), 30f, 0f, sa.Data.DefaultDangerColor);

            for (int i = 0; i < 3; i++)
            {
                sa.DrawLine(Center, 0, 0, 20000, $"P6C_宇宙流星_陨石指引线{i}",
                    (i - 1) * 90f.DegToRad(), 40f, 20f, sa.Data.DefaultSafeColor);
            }
        }
        else
        {
            sa.DrawGuidance(new Vector3(100, 0, 114.5f).RotateAndExtend(Center, crowdSafeRegion * 90f.DegToRad()), 0,
                20000, $"P6C_宇宙流星_陨石指路", sa.Data.DefaultSafeColor);
        }
    }

    [ScriptMethod(name: "P6C_宇宙流星_删除宇宙流星绘图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31668"],
        userControl: Debugging, suppress: 500)]
    public void P6C_宇宙流星_删除宇宙流星绘图(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        _top.P6.陨石目标收集完毕 = false;
        _top.P6.Reset(sa);
        sa.Method.RemoveDraw(".*");
    }

    [ScriptMethod(name: "P6C_宇宙流星_机制结束后", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:31668"],
        userControl: true, suppress: 500)]
    public void P6C_宇宙流星_机制结束后(Event ev, ScriptAccessory sa)
    {
        if (_top.当前阶段 < 6) return;
        // 如果全员存活
        foreach (var member in sa.Data.PartyList)
        {
            var obj = sa.GetById(member);
            if (obj == null) return;
            if (obj.IsDead) return;
        }
        sa.Method.TextInfo($"超越极限，迎接胜利吧！", 2000);
    }

    #endregion 宇宙流星

    private class P6StateParams
    {
        public ulong BossId = 0;
        public bool 启用普攻提示;

        public bool 宇宙天箭是内天箭 = false;
        public bool 宇宙天箭类型判断完毕 = false;
        public int 宇宙天箭判定次数 = 0;

        public int 解限波动炮第一炮方位 = -1;
        public bool 解限波动炮是顺时针 = false;
        public int 玩家脚下黄圈轮数 = 0;
        public bool 解限波动炮方向判断完毕 = false;

        public int 波动炮判定次数 = 0;

        public List<int> 陨石目标 = [];

        public volatile bool 宇宙天箭读条开始;
        public volatile bool 宇宙龙炎绘图开启;
        public volatile bool 波动炮八方绘图开启;
        public volatile bool 解限波动炮跑动方向绘图;
        public volatile bool 脚下出现黄圈;
        public volatile bool 波动炮分摊绘图开启;
        public volatile bool 陨石目标收集完毕;

        public void Reset(ScriptAccessory sa)
        {
            BossId = 0;
            陨石目标 = [];
            ResetAutoAttack(sa, true);
            ResetCosmoArrow(sa);
            ResetUnlimitedWaveCannon();
            ResetSpreadWaveCannon();
        }

        public void ResetAutoAttack(ScriptAccessory sa, bool disable)
        {
            if (disable) 启用普攻提示 = false;
            sa.Method.RemoveDraw("P6_普通攻击绘图.*");
        }

        public void ResetCosmoArrow(ScriptAccessory sa)
        {
            宇宙天箭是内天箭 = false;
            宇宙天箭类型判断完毕 = false;
            宇宙天箭判定次数 = 0;
            sa.Method.RemoveDraw("P6A_宇宙天箭_.*");
        }

        public void ResetUnlimitedWaveCannon()
        {
            解限波动炮第一炮方位 = -1;
            解限波动炮是顺时针 = false;
            玩家脚下黄圈轮数 = 0;
            解限波动炮方向判断完毕 = false;
        }

        public void ResetSpreadWaveCannon()
        {
            波动炮判定次数 = 0;
        }

    }

}

#region 优先级字典
internal class PriorityEntry
{
    public int Key { get; init; }
    public string Name { get; set; } = "";
    public int Value { get; set; }
}

internal class PriorityDict
{
    private readonly Dictionary<int, PriorityEntry> _entries = [];
    public IReadOnlyDictionary<int, PriorityEntry> Entries => _entries;

    public string Title { get; set; } = "";
    public string Annotation { get; set; } = "";
    public int ActionCount { get; set; } = 0;

    private static readonly List<string> DefaultName = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];

    /// <summary>
    /// 索引器，直接读写对应Key的Value
    /// 若Key不存在则抛出异常
    /// </summary>
    public int this[int key]
    {
        get => Entries[key].Value;
        set => Entries[key].Value = value;
    }

    public void Init(string title, IReadOnlyList<string>? names = null, bool refreshActionCount = true)
    {
        // _pd.Init("八人机制");
        // _pd.Init("四人机制", ["T", "H", "D1", "D2"]);

        var resolvedNames = names ?? DefaultName;
        for (var i = _entries.Count - 1; i >= resolvedNames.Count; i--)
            _entries.Remove(i);

        for (var i = 0; i < resolvedNames.Count; i++)
        {
            if (!_entries.TryGetValue(i, out var entry))
            {
                entry = new PriorityEntry { Key = i };
                _entries.Add(i, entry);
            }
            entry.Name = resolvedNames[i];
            entry.Value = 0;
        }

        Title = title;
        Annotation = "";
        if (refreshActionCount)
            ActionCount = 0;
    }

    /// <summary>
    /// 为特定Key增加优先级
    /// </summary>
    /// <param name="key">key</param>
    /// <param name="priority">优先级数值</param>
    public void AddPriority(int key, int priority)
    {
        if (!Entries.TryGetValue(key, out var entry))
            throw new KeyNotFoundException($"Key {key} 不存在");
        entry.Value += priority;
    }

    /// <summary>
    /// 从 Entries 中找到前 <paramref name="count"/> 个数值最小的，得到新的列表返回，名次从 0 开始
    /// </summary>
    public List<PriorityEntry> SelectLowestEntries(int count)
        => SelectEntries(0, count);

    /// <summary>
    /// 从 Entries 中找到前 <paramref name="count"/> 个数值最大的，得到新的列表返回，名次从 0 开始
    /// </summary>
    public List<PriorityEntry> SelectHighestEntries(int count)
        => SelectEntries(0, count, true);

    private IOrderedEnumerable<PriorityEntry> Ordered(bool descending)
    {
        var entries = Entries.Values;

        return (descending
                ? entries.OrderByDescending(e => e.Value)
                : entries.OrderBy(e => e.Value))
            .ThenBy(e => e.Key);
    }

    /// <summary>
    /// 按指定排序方向对 Entries 排序后，跳过前 <paramref name="skip"/> 个条目，
    /// 再取接下来的 <paramref name="count"/> 个条目，返回新的列表。
    /// </summary>
    public List<PriorityEntry> SelectEntries(int skip, int count, bool descending = false)
        => Ordered(descending).Skip(skip).Take(count).ToList();

    /// <summary>
    /// 按指定排序方向对 Entries 排序后，获取指定名次的条目。
    /// </summary>
    public PriorityEntry GetEntryAtRank(int rank, bool descending = false)
        => Ordered(descending).ElementAt(rank);

    /// <summary>
    /// 按指定排序方向对 Entries 排序后，获取指定 key 对应的名次（从 0 开始）。
    /// </summary>
    public int GetRankOfKey(int key, bool descending = false)
    {
        if (!Entries.ContainsKey(key))
            throw new ArgumentOutOfRangeException(nameof(key));

        return Ordered(descending).ToList()
            .FindIndex(entry => entry.Key == key);
    }

    /// <summary>
    /// 一次性增加优先级数值
    /// 通常适用于特殊优先级（如H-T-D-H）
    /// </summary>
    public void AddPriorities(List<int> priorities)
    {
        if (Entries.Count != priorities.Count)
            throw new ArgumentException("输入的列表与内部设置长度不同");

        for (var i = 0; i < Entries.Count; i++)
            AddPriority(i, priorities[i]);
    }

    /// <summary>
    /// 输出优先级字典的Key与优先级
    /// </summary>
    public string ShowPriorities(bool showName = true)
    {
        var str = $"{Title} ({ActionCount}-th) 优先级字典：\n";
        if (!string.IsNullOrEmpty(Annotation))
            str += $"{Annotation}\n";
        if (Entries.Count == 0)
        {
            str += $"PriorityDict Empty.\n";
            return str;
        }
        foreach (var entry in Entries.Values)
        {
            str += $"Key {entry.Key} {(showName ? $"({entry.Name})" : "")}, Value {entry.Value}\n";
        }

        return str;
    }

    public void AddActionCount(int count = 1)
    {
        ActionCount += count;
    }

    public string ShowGroup(string name, List<PriorityEntry> entryList)
    {
        return $"{name}：{string.Join(" ", entryList.Select(x => $"({x.Name}, {x.Value})"))}";
    }
}

#endregion 优先级字典 类

#region 函数集
internal static class EventExtensions
{

    private static bool ParseHexId(string? idStr, out uint id)
    {
        id = 0;
        if (string.IsNullOrEmpty(idStr)) return false;
        try
        {
            var idStr2 = idStr.Replace("0x", "");
            id = uint.Parse(idStr2, System.Globalization.NumberStyles.HexNumber);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool TryParseVfxHandle(this Event ev, out nint handleId)
    {
        handleId = 0;
        var rawHandle = ev["Handle"];
        if (string.IsNullOrWhiteSpace(rawHandle))
            return false;

        var handleText = rawHandle.Trim();
        if (handleText.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            handleText = handleText[2..];

        return nint.TryParse(handleText, System.Globalization.NumberStyles.HexNumber, null, out handleId);
    }

    public static uint Id0(this Event ev)
    {
        return ParseHexId(ev["Id"], out var id) ? id : 0;
    }

    public static uint Index(this Event ev)
    {
        return JsonConvert.DeserializeObject<uint>(ev["Index"]);
    }

    public static uint DurationMilliseconds(this Event ev)
    {
        return JsonConvert.DeserializeObject<uint>(ev["DurationMilliseconds"]);
    }

    public static uint DataId(this Event ev)
    {
        return JsonConvert.DeserializeObject<uint>(ev["DataId"]);
    }

    public static uint SourceDataId(this Event @event)
    {
        return JsonConvert.DeserializeObject<uint>(@event["SourceDataId"]);
    }
}

internal static class IbcHelper
{
    public static IGameObject? GetById(this ScriptAccessory sa, ulong gameObjectId)
    {
        return sa.Data.Objects.SearchById(gameObjectId);
    }

    public static IGameObject? GetMe(this ScriptAccessory sa)
    {
        return sa.Data.Objects.LocalPlayer;
    }

    public static IEnumerable<IGameObject?> GetByDataId(this ScriptAccessory sa, uint dataId)
    {
        return sa.Data.Objects.Where(x => x.DataId == dataId);
    }

    public static string GetPlayerJob(this ScriptAccessory sa, IPlayerCharacter? playerObject, bool fullName = false)
    {
        if (playerObject == null) return "None";
        return fullName ? playerObject.ClassJob.Value.Name.ToString() : playerObject.ClassJob.Value.Abbreviation.ToString();
    }

    public static float GetStatusRemainingTime(this ScriptAccessory sa, IBattleChara? battleChara, uint statusId)
    {
        if (battleChara == null || !battleChara.IsValid()) return 0;
        unsafe
        {
            BattleChara* charaStruct = (BattleChara*)battleChara.Address;
            var statusIdx = charaStruct->GetStatusManager()->GetStatusIndex(statusId);
            return charaStruct->GetStatusManager()->GetRemainingTime(statusIdx);
        }
    }

    public static ushort GetStatusStackCount(this ScriptAccessory sa, IBattleChara? battleChara, uint statusId)
    {
        if (battleChara == null || !battleChara.IsValid()) return 0;
        unsafe
        {
            BattleChara* charaStruct = (BattleChara*)battleChara.Address;
            var statusIdx = charaStruct->GetStatusManager()->GetStatusIndex(statusId);
            if (statusIdx < 0) return 0;
            return charaStruct->StatusManager.Status[statusIdx].Param;
        }
    }

    public static List<ulong> GetTetherSource(this ScriptAccessory sa, IBattleChara? battleChara, uint tetherId)
    {
        List<ulong> tetherSourceId = [];
        if (battleChara == null || !battleChara.IsValid()) return [];
        unsafe
        {
            BattleChara* chara = (BattleChara*)battleChara.Address;
            var tetherList = chara->Vfx.Tethers;

            foreach (var tether in tetherList)
            {
                if (tether.Id != tetherId) continue;
                tetherSourceId.Add(tether.TargetId.ObjectId);
            }
        }
        return tetherSourceId;
    }

    public static unsafe byte? GetTransformationId(this ScriptAccessory sa, IGameObject? obj)
    {
        if (obj == null) return null;
        Character* objStruct = (Character*)obj.Address;
        return objStruct->Timeline.ModelState;
    }
}
#region 计算函数

internal static class MathTools
{
    public static float DegToRad(this float deg) => (deg + 360f) % 360f / 180f * float.Pi;
    public static float RadToDeg(this float rad) => (rad + 2 * float.Pi) % (2 * float.Pi) / float.Pi * 180f;

    /// <summary>
    /// 获得任意点与中心点的弧度值，以(0, 0, 1)方向为0，以(1, 0, 0)方向为pi/2。
    /// 即，逆时针方向增加。
    /// </summary>
    /// <param name="point">任意点</param>
    /// <param name="center">中心点</param>
    /// <returns></returns>
    public static float GetRadian(this Vector3 point, Vector3 center)
        => MathF.Atan2(point.X - center.X, point.Z - center.Z);

    /// <summary>
    /// 获得任意点与中心点的长度。
    /// </summary>
    /// <param name="point">任意点</param>
    /// <param name="center">中心点</param>
    /// <returns></returns>
    public static float GetLength(this Vector3 point, Vector3 center)
        => new Vector2(point.X - center.X, point.Z - center.Z).Length();

    public static string ToStr(this Vector3 point, int digits = 2)
        => $"({point.X.ToString($"F{digits}")}, {point.Y.ToString($"F{digits}")}, {point.Z.ToString($"F{digits}")})";

    /// <summary>
    /// 将任意点以中心点为圆心，逆时针旋转并延长。
    /// </summary>
    /// <param name="point">任意点</param>
    /// <param name="center">中心点</param>
    /// <param name="radian">旋转弧度</param>
    /// <param name="length">基于该点延伸长度</param>
    /// <returns></returns>
    public static Vector3 RotateAndExtend(this Vector3 point, Vector3 center, float radian, float length = 0)
    {
        var baseRad = point.GetRadian(center);
        var baseLength = point.GetLength(center);
        var rotRad = baseRad + radian;
        return new Vector3(
            center.X + MathF.Sin(rotRad) * (length + baseLength),
            center.Y,
            center.Z + MathF.Cos(rotRad) * (length + baseLength)
        );
    }

    /// <summary>
    /// 获得某角度所在划分区域
    /// </summary>
    /// <param name="radian">输入弧度</param>
    /// <param name="regionNum">区域划分数量</param>
    /// <param name="baseRegionIdx">0度所在区域的初始Idx</param>>
    /// <param name="isDiagDiv">是否为斜分割，默认为false</param>
    /// <param name="isCw">是否顺时针增加，默认为false</param>
    /// <returns></returns>
    public static int RadianToRegion(this float radian, int regionNum, int baseRegionIdx = 0, bool isDiagDiv = false, bool isCw = false)
    {
        var sepRad = float.Pi * 2 / regionNum;
        var inputAngle = radian * (isCw ? -1 : 1) + (isDiagDiv ? sepRad / 2 : 0);
        var rad = (inputAngle + 4 * float.Pi) % (2 * float.Pi);
        return ((int)Math.Floor(rad / sepRad) + baseRegionIdx + regionNum) % regionNum;
    }

    /// <summary>
    /// 将输入点左右折叠
    /// </summary>
    /// <param name="point">待折叠点</param>
    /// <param name="centerX">中心折线坐标点</param>
    /// <returns></returns>
    public static Vector3 FoldPointHorizon(this Vector3 point, float centerX)
        => point with { X = 2 * centerX - point.X };

    /// <summary>
    /// 将输入点上下折叠
    /// </summary>
    /// <param name="point">待折叠点</param>
    /// <param name="centerZ">中心折线坐标点</param>
    /// <returns></returns>
    public static Vector3 FoldPointVertical(this Vector3 point, float centerZ)
        => point with { Z = 2 * centerZ - point.Z };

    /// <summary>
    /// 将输入点中心对称
    /// </summary>
    /// <param name="point">输入点</param>
    /// <param name="center">中心点</param>
    /// <returns></returns>
    public static Vector3 PointCenterSymmetry(this Vector3 point, Vector3 center)
        => point.RotateAndExtend(center, float.Pi, 0);

    /// <summary>
    /// 获取给定整数的指定位数
    /// </summary>
    /// <param name="val">给定数值</param>
    /// <param name="x">对应位数，个位为0</param>
    /// <returns>返回指定位的数字，如果x超出范围返回0</returns>
    public static int GetDecimalDigit(this int val, int x)
        => (int)(Math.Abs(val) / Math.Pow(10, x) % 10);

    /// <summary>
    /// 获取整数的指定二进制位值
    /// </summary>
    /// <param name="val">给定数值</param>
    /// <param name="bitPosition">二进制位位置，从最低位开始，最低位为0</param>
    /// <returns>返回指定位的值：0 或 1</returns>
    public static int GetBinaryBit(this int val, int bitPosition)
        => (val >> bitPosition) & 1;

    /// <summary>
    /// 获得两个弧度的差值，以 radReference 为 0，逆时针增加大于 0
    /// </summary>
    /// <param name="rad">取值角度</param>
    /// <param name="radReference">参考角度</param>
    /// <returns></returns>
    public static float GetDiffRad(this float rad, float radReference)
    {
        var diff = (rad - radReference + 4 * float.Pi) % (2 * float.Pi);
        if (diff > float.Pi) diff -= 2 * float.Pi;
        return diff;
    }
}

#endregion 计算函数

#region 位置序列函数
internal static class IndexHelper
{
    /// <summary>
    /// 输入玩家dataId，获得对应的位置index
    /// </summary>
    /// <param name="pid">玩家SourceId</param>
    /// <param name="sa"></param>
    /// <returns>该玩家对应的位置index</returns>
    public static int GetPlayerIdIndex(this ScriptAccessory sa, ulong pid)
    {
        // 获得玩家 IDX
        return sa.Data.PartyList.IndexOf((uint)pid);
    }

    /// <summary>
    /// 获得主视角玩家对应的位置index
    /// </summary>
    /// <param name="sa"></param>
    /// <returns>主视角玩家对应的位置index</returns>
    public static int GetMyIndex(this ScriptAccessory sa)
    {
        return sa.Data.PartyList.IndexOf(sa.Data.Me);
    }

    /// <summary>
    /// 输入玩家dataId，获得对应的位置称呼，输出字符仅作文字输出用
    /// </summary>
    /// <param name="pid">玩家SourceId</param>
    /// <param name="sa"></param>
    /// <returns>该玩家对应的位置称呼</returns>
    public static string GetPlayerJobById(this ScriptAccessory sa, uint pid)
    {
        // 获得玩家职能简称，无用处，仅作DEBUG输出
        var idx = sa.Data.PartyList.IndexOf(pid);
        var str = sa.GetPlayerJobByIndex(idx);
        return str;
    }

    /// <summary>
    /// 输入位置index，获得对应的位置称呼，输出字符仅作文字输出用
    /// </summary>
    /// <param name="idx">位置index</param>
    /// <param name="fourPeople">是否为四人迷宫</param>
    /// <param name="sa"></param>
    /// <returns></returns>
    public static string GetPlayerJobByIndex(this ScriptAccessory sa, int idx, bool fourPeople = false)
    {
        List<string> role8 = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];
        List<string> role4 = ["T", "H", "D1", "D2"];
        if (idx < 0 || idx >= 8 || (fourPeople && idx >= 4))
            return "Unknown";
        return fourPeople ? role4[idx] : role8[idx];
    }
}
#endregion 位置序列函数

#region 绘图函数

internal static class DrawTools
{
    private static CancellationTokenSource _lifecycleCts = new();

    public static void ResetLifecycle()
    {
        _lifecycleCts.Cancel();
        _lifecycleCts.Dispose();
        _lifecycleCts = new CancellationTokenSource();
    }

    public static async void TextInfo(this ScriptAccessory sa, string msg,
        int delayMs = 0, int destroyMs = 3000, bool isWarning = false)
    {
        var token = _lifecycleCts.Token;
        try
        {
            await Task.Delay(delayMs, token);
            sa.Method.TextInfo(msg, destroyMs, isWarning);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public static async void TTS(this ScriptAccessory sa, string msg,
        int delayMs = 0, int voiceSpeed = 3)
    {
        var token = _lifecycleCts.Token;
        try
        {
            await Task.Delay(delayMs, token);
            sa.Method.TTS(msg, voiceSpeed);
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// 返回绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">绘图基准，可为UID或位置</param>
    /// <param name="targetObj">绘图指向目标，可为UID或位置</param>
    /// <param name="delay">延时delay ms出现</param>
    /// <param name="destroy">绘图自出现起，经destroy ms消失</param>
    /// <param name="name">绘图名称</param>
    /// <param name="radian">绘制图形弧度范围</param>
    /// <param name="rotation">绘制图形旋转弧度，以owner面前为基准，逆时针增加</param>
    /// <param name="width">绘制图形宽度，部分图形可保持与长度一致</param>
    /// <param name="length">绘制图形长度，部分图形可保持与宽度一致</param>
    /// <param name="innerWidth">绘制图形内宽，部分图形可保持与长度一致</param>
    /// <param name="innerLength">绘制图形内长，部分图形可保持与宽度一致</param>
    /// <param name="drawModeEnum">绘图方式</param>
    /// <param name="drawTypeEnum">绘图类型</param>
    /// <param name="color">使用颜色</param>
    /// <param name="byTime">动画效果随时间填充</param>
    /// <param name="byY">动画效果随距离变更</param>
    /// <param name="draw">是否直接绘图</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawOwnerBase(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name,
        float radian, float rotation, float width, float length, float innerWidth, float innerLength,
        DrawModeEnum drawModeEnum, DrawTypeEnum drawTypeEnum, Vector4 color,
        bool byTime = false, bool byY = false, bool draw = true, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, drawTypeEnum, color, draw, update,
            drawModeEnum, targetObj, new(width, length), new(innerWidth, innerLength), radian, rotation, byTime, byY);

    private static DrawPropertiesEdit DrawShape(ScriptAccessory sa, object ownerObj,
        int delay, int destroy, string name, DrawTypeEnum type, Vector4 color, bool draw,
        DrawCallbackDelegate? update, DrawModeEnum mode, object? targetObj = null,
        Vector2 scale = default, Vector2 innerScale = default, float radian = 0, float rotation = 0,
        bool byTime = false, bool byY = false)
    {
        var dp = CreateDrawProperties(sa, ownerObj, delay, destroy, name, color);
        dp.Scale = scale;
        dp.InnerScale = innerScale;
        dp.Radian = radian;
        dp.Rotation = rotation;
        dp.ScaleMode |= byTime ? ScaleMode.ByTime : ScaleMode.None;
        dp.ScaleMode |= byY ? ScaleMode.YByDistance : ScaleMode.None;

        if (targetObj != null) SetDrawTarget(dp, targetObj);
        return SendIfRequested(sa, mode, type, dp, draw, update);
    }

    private static void SetDrawTarget(DrawPropertiesEdit dp, object targetObj)
    {
        switch (targetObj)
        {
            case 0:
            case 0u:
                break;
            case uint u:
                dp.TargetObject = u;
                break;
            case ulong ul:
                dp.TargetObject = ul;
                break;
            case Vector3 tpos:
                dp.TargetPosition = tpos;
                break;
            default:
                throw new ArgumentException($"targetObj {targetObj} 的目标类型 {targetObj.GetType()} 输入错误");
        }

    }

    private static DrawPropertiesEdit CreateDrawProperties(ScriptAccessory sa, object ownerObj,
        int delay, int destroy, string name, Vector4 color)
    {
        var dp = sa.Data.GetDefaultDrawProperties();
        dp.Name = name;
        dp.Color = color;
        dp.Delay = delay;
        dp.DestoryAt = destroy;
        switch (ownerObj)
        {
            case uint u:
                dp.Owner = u;
                break;
            case ulong ul:
                dp.Owner = ul;
                break;
            case Vector3 spos:
                dp.Position = spos;
                break;
            default:
                throw new ArgumentException($"ownerObj {ownerObj} 的目标类型 {ownerObj.GetType()} 输入错误");
        }
        return dp;
    }

    private static DrawPropertiesEdit SendIfRequested(ScriptAccessory sa, DrawModeEnum mode,
        DrawTypeEnum type, DrawPropertiesEdit dp, bool draw, DrawCallbackDelegate? update)
    {
        if (!draw) return dp;
        if (update == null)
            sa.Method.SendDraw(mode, type, dp);
        else
            sa.Method.SendDraw(mode, type, dp, update);
        return dp;
    }

    /// <summary>
    /// 返回指路绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">出发点</param>
    /// <param name="targetObj">结束点</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="rotation">箭头旋转角度</param>
    /// <param name="width">箭头宽度</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawGuidance(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name,
        Vector4 color, float rotation = 0, float width = 1f, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Imgui, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Displacement, color, draw, update,
            drawMode, targetObj, new(width), rotation: rotation, byY: true);

    public static DrawPropertiesEdit DrawGuidance(this ScriptAccessory sa,
        object targetObj, int delay, int destroy, string name, Vector4 color, float rotation = 0, float width = 1f,
        bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Imgui, DrawCallbackDelegate? update = null)
        => sa.DrawGuidance((ulong)sa.Data.Me, targetObj, delay, destroy, name, color, rotation, width, draw, drawMode, update);

    /// <summary>
    /// 返回圆形绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">圆心</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="scale">圆形径长</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawCircle(this ScriptAccessory sa,
        object ownerObj, int delay, int destroy, string name,
        float scale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Circle, color, draw, update,
            drawMode, scale: new(scale), radian: float.Tau, byTime: byTime);

    /// <summary>
    /// 返回环形绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">圆心</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="outScale">外径</param>
    /// <param name="innerScale">内径</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawDonut(this ScriptAccessory sa,
        object ownerObj, int delay, int destroy, string name,
        float outScale, float innerScale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Donut, color, draw, update,
            drawMode, scale: new(outScale), innerScale: new(innerScale), radian: float.Tau, byTime: byTime);

    /// <summary>
    /// 返回扇形绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">圆心</param>
    /// <param name="targetObj">目标</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="radian">弧度</param>
    /// <param name="rotation">旋转角度</param>
    /// <param name="outScale">外径</param>
    /// <param name="innerScale">内径</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawFan(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name, float radian, float rotation,
        float outScale, float innerScale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, innerScale == 0 ? DrawTypeEnum.Fan : DrawTypeEnum.Donut,
            color, draw, update, drawMode, targetObj, new(outScale), new(innerScale), radian, rotation, byTime);

    public static DrawPropertiesEdit DrawFan(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name, float radian, float rotation,
        float outScale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default,
        DrawCallbackDelegate? update = null)
        => sa.DrawFan(ownerObj, targetObj, delay, destroy, name, radian, rotation, outScale, 0,
            color, byTime, draw, drawMode, update);

    public static DrawPropertiesEdit DrawFan(this ScriptAccessory sa,
        object ownerObj, int delay, int destroy, string name, float radian, float rotation,
        float outScale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default,
        DrawCallbackDelegate? update = null)
        => sa.DrawFan(ownerObj, 0, delay, destroy, name, radian, rotation, outScale, 0,
            color, byTime, draw, drawMode, update);

    public static DrawPropertiesEdit DrawFan(this ScriptAccessory sa,
        object ownerObj, int delay, int destroy, string name, float radian, float rotation,
        float outScale, float innerScale, Vector4 color, bool byTime = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => sa.DrawFan(ownerObj, 0, delay, destroy, name, radian, rotation, outScale, innerScale,
            color, byTime, draw, drawMode, update);

    /// <summary>
    /// 返回矩形绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">矩形起始</param>
    /// <param name="targetObj">目标</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="rotation">旋转角度</param>
    /// <param name="width">矩形宽度</param>
    /// <param name="length">矩形长度</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="byY">是否随距离扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawRect(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name, float rotation,
        float width, float length, Vector4 color, bool byTime = false, bool byY = false,
        bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Rect, color, draw, update,
            drawMode, targetObj, new(width, length), rotation: rotation, byTime: byTime, byY: byY);

    public static DrawPropertiesEdit DrawRect(this ScriptAccessory sa,
        object ownerObj, int delay, int destroy, string name, float rotation,
        float width, float length, Vector4 color, bool byTime = false, bool byY = false,
        bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => sa.DrawRect(ownerObj, 0, delay, destroy, name, rotation, width, length, color, byTime, byY, draw, drawMode, update);

    /// <summary>
    /// 返回背对绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="targetObj">目标</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawSightAvoid(this ScriptAccessory sa,
        object targetObj, int delay, int destroy, string name, Vector4 color, bool draw = true, DrawCallbackDelegate? update = null, DrawModeEnum drawMode = DrawModeEnum.Default)
        => DrawShape(sa, sa.Data.Me, delay, destroy, name, DrawTypeEnum.SightAvoid, color, draw, update,
            drawMode, targetObj);

    /// <summary>
    /// 返回击退绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="targetObj">击退源</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="width">箭头宽</param>
    /// <param name="length">箭头长</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawKnockBack(this ScriptAccessory sa,
        object targetObj, int delay, int destroy, string name, float width, float length,
        Vector4 color, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Default, DrawCallbackDelegate? update = null)
        => DrawShape(sa, sa.Data.Me, delay, destroy, name, DrawTypeEnum.Displacement, color, draw, update,
            drawMode, targetObj, new(width, length), rotation: float.Pi);

    /// <summary>
    /// 返回线型绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">线条起始</param>
    /// <param name="targetObj">线条目标</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="rotation">旋转角度</param>
    /// <param name="width">线条宽度</param>
    /// <param name="length">线条长度</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="byY">是否随距离扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawLine(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name, float rotation,
        float width, float length, Vector4 color, bool byTime = false, bool byY = false,
        bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Vfx, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Line, color, draw, update,
            drawMode, targetObj, new(width, length), radian: 1, rotation: rotation, byTime: byTime, byY: byY);

    /// <summary>
    /// 返回箭头绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">箭头起始</param>
    /// <param name="targetObj">箭头目标</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="rotation">旋转角度</param>
    /// <param name="width">箭头宽度</param>
    /// <param name="length">箭头长度</param>
    /// <param name="byTime">是否随时间扩充</param>
    /// <param name="byY">是否随距离扩充</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawArrow(this ScriptAccessory sa,
        object ownerObj, object targetObj, int delay, int destroy, string name, float rotation,
        float width, float length, Vector4 color,
        bool byTime = false, bool byY = false, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Imgui, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Arrow, color, draw, update,
            drawMode, targetObj, new(width, length), radian: 1, rotation: rotation, byTime: byTime, byY: byY);

    /// <summary>
    /// 返回两对象间连线绘图
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="ownerObj">起始源</param>
    /// <param name="targetObj">目标源</param>
    /// <param name="delay">延时</param>
    /// <param name="destroy">消失时间</param>
    /// <param name="name">绘图名字</param>
    /// <param name="width">线宽</param>
    /// <param name="color">使用颜色</param>
    /// <param name="draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawConnection(this ScriptAccessory sa, object ownerObj, object targetObj,
        int delay, int destroy, string name, Vector4 color, float width = 1f, bool draw = true, DrawModeEnum drawMode = DrawModeEnum.Imgui, DrawCallbackDelegate? update = null)
        => DrawShape(sa, ownerObj, delay, destroy, name, DrawTypeEnum.Line, color, draw, update,
            drawMode, targetObj, new(width), byY: true);

    public static DrawPropertiesEdit DrawText(this ScriptAccessory sa, object ownerObj,
        int delay, int destroy, string name, Vector4 color, string text, TextPlacement tp,
        float fontSize = 1f, bool draw = true, DrawCallbackDelegate? update = null, DrawModeEnum drawMode = DrawModeEnum.Dx11)
    {
        var dp = CreateDrawProperties(sa, ownerObj, delay, destroy, name, color);
        dp.Scale = new Vector2(fontSize);
        dp.Text = text;
        dp.TextPlacement = tp;
        dp.Decal = false;
        return SendIfRequested(sa, drawMode, DrawTypeEnum.Text, dp, draw, update);
    }

    public static DrawPropertiesEdit DrawPolygon(this ScriptAccessory sa, object ownerObj,
        int delay, int destroy, string name, List<Vector3[]> polygon, Vector4 color,
        PolygonSpace space = PolygonSpace.Local, bool draw = true, DrawCallbackDelegate? update = null, DrawModeEnum drawMode = DrawModeEnum.Dx11)
    {
        var dp = CreateDrawProperties(sa, ownerObj, delay, destroy, name, color);
        dp.PolygonSpace = space;
        dp.Polygon = polygon;
        return SendIfRequested(sa, drawMode, DrawTypeEnum.Polygon, dp, draw, update);
    }

    /// <summary>
    /// 赋予输入的dp以仇恨顺序绘图
    /// </summary>
    /// <param name="self"></param>
    /// <param name="setOwner">获得目标赋值给owner</param>
    /// <param name="orderIdx">仇恨顺序，从1开始</param>
    /// <returns></returns>
    public static DrawPropertiesEdit SetEnmityOrder(this DrawPropertiesEdit self, bool setOwner, uint orderIdx)
    {
        if (setOwner)
        {
            self.CentreResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
            self.CentreOrderIndex = orderIdx;
        }
        else
        {
            self.TargetResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
            self.TargetOrderIndex = orderIdx;
        }

        return self;
    }

    /// <summary>
    /// 赋予输入的dp以远近目标绘图
    /// </summary>
    /// <param name="self"></param>
    /// <param name="setOwner">获得目标赋值给owner</param>
    /// <param name="isNearOrder">从owner计算，近顺序或远顺序</param>
    /// <param name="orderIdx">从1开始</param>
    /// <returns></returns>
    public static DrawPropertiesEdit SetDistanceOrder(this DrawPropertiesEdit self, bool setOwner,
        bool isNearOrder, uint orderIdx)
    {
        if (setOwner)
        {
            self.CentreResolvePattern = isNearOrder
                ? PositionResolvePatternEnum.PlayerNearestOrder
                : PositionResolvePatternEnum.PlayerFarestOrder;
            self.CentreOrderIndex = orderIdx;
        }
        else
        {
            self.TargetResolvePattern = isNearOrder
                ? PositionResolvePatternEnum.PlayerNearestOrder
                : PositionResolvePatternEnum.PlayerFarestOrder;
            self.TargetOrderIndex = orderIdx;
        }
        return self;
    }

    /// <summary>
    /// 赋予输入的dp以owner目标为源的绘图
    /// </summary>
    /// <param name="self"></param>
    /// <param name="setOwner">获得目标赋值给owner</param>
    /// <returns></returns>
    public static DrawPropertiesEdit SetOwnerTarget(this DrawPropertiesEdit self, bool setOwner)
    {
        if (setOwner)
            self.CentreResolvePattern = PositionResolvePatternEnum.OwnerTarget;
        else
            self.TargetResolvePattern = PositionResolvePatternEnum.OwnerTarget;
        return self;
    }

    /// <summary>
    /// 在指定位置添加Omen
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="position">生成位置</param>
    /// <param name="omenId">omenID</param>
    /// <param name="delayMs">延时</param>
    /// <param name="destroyMs">消失时间</param>
    /// <param name="omenScale">omen缩放倍数</param>
    /// <param name="color">omen颜色</param>
    /// <param name="rotation">omen旋转弧度</param>
    /// <param name="speed">播放速度</param>
    /// <returns></returns>
    public static void DrawOmen(this ScriptAccessory sa, Vector3 position, uint omenId,
        int delayMs, int destroyMs, Vector3 omenScale, Vector4? color = null, float rotation = 0f, float speed = 1f)
    {
        Task.Delay(Math.Max(50, delayMs)).ContinueWith(t =>
        {
            var handle = sa.Method.VfxMethod.CreateOmen(omenId,
                omenScale, position, rotation,
                color ?? Vector4.One, destroyAt: destroyMs);
            sa.Method.RunOnMainThreadAsync(() =>
            {
                sa.Method.VfxMethod.SetVfxSpeed(handle, speed);
            });
        });
    }

    /// <summary>
    /// 在实体上添加Lockon
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="objectId">实体</param>
    /// <param name="lockonId">头标ID</param>
    /// <param name="delayMs">延时</param>
    /// <param name="destroyMs">消失时间</param>
    /// <param name="iconScale">头标缩放倍数</param>
    /// <param name="speed">播放速度</param>
    /// <returns></returns>
    public static void DrawLockOn(this ScriptAccessory sa, ulong objectId, uint lockonId,
        int delayMs, int destroyMs, float iconScale = 2f, float speed = 1)
    {
        Task.Delay(Math.Max(50, delayMs)).ContinueWith(t =>
        {
            var handle = sa.Method.VfxMethod.CreateLockOn(lockonId, objectId, Vector4.One, destroyAt: destroyMs,
                (ref Vector4 color, ref Vector4 pos, ref Vector3 scale) =>
                {
                    scale = new Vector3(iconScale, iconScale, iconScale);
                });
            sa.Method.RunOnMainThreadAsync(() =>
            {
                sa.Method.VfxMethod.SetVfxSpeed(handle, speed);
            });
        });
    }

    /// <summary>
    /// 在指定位置添加Lockon
    /// </summary>
    /// <param name="sa"></param>
    /// <param name="position">生成位置</param>
    /// <param name="lockonId">头标ID</param>
    /// <param name="delayMs">延时</param>
    /// <param name="destroyMs">消失时间</param>
    /// <param name="objIdBias">生成虚拟实体ID偏置</param>
    /// <param name="iconScale">头标缩放倍数</param>
    /// <param name="speed">播放速度</param>
    /// <returns></returns>
    public static void DrawLockOn(this ScriptAccessory sa, Vector3 position, uint lockonId,
        int delayMs, int destroyMs, uint objIdBias = 0, float iconScale = 2f, float speed = 1)
    {
        var virtualObjectId = 0x40001234u + objIdBias;
        var objHandle = sa.Method.ObjectMethod.CreateEmptyChara(virtualObjectId);

        Task.Delay(Math.Max(50, delayMs)).ContinueWith(t =>
        {
            var handle = sa.Method.VfxMethod.CreateLockOn(lockonId, virtualObjectId, Vector4.One, destroyAt: destroyMs,
                (ref Vector4 color, ref Vector4 pos, ref Vector3 scale) =>
                {
                    scale = new Vector3(iconScale, iconScale, iconScale);
                    unsafe
                    {
                        var obj = (BattleChara*)objHandle;
                        obj->Position = position;
                    }
                });
            sa.Method.RunOnMainThreadAsync(() =>
            {
                sa.Method.VfxMethod.SetVfxSpeed(handle, speed);
            });
            Task.Delay(destroyMs).ContinueWith(t =>
            {
                if (sa.GetById(virtualObjectId) is not { } obj) return;
                sa.Method.ObjectMethod.DestoryChara(objHandle);
            });
        });
    }

    public static void DrawCountDown(this ScriptAccessory sa, ulong objectId,
        int delayMs, float iconScale = 2f, float speed = 1)
        => sa.DrawLockOn(objectId, 184, delayMs, (int)(6000f / speed), iconScale, speed);

    public static void DrawCountDown(this ScriptAccessory sa, Vector3 position,
        int delayMs,  uint objIdBias = 0, float iconScale = 2f, float speed = 1)
        => sa.DrawLockOn(position, 184, delayMs, (int)(6000f / speed), objIdBias, iconScale, speed);

    public static void DrawLaser(this ScriptAccessory sa, Vector3 position,
        int delayMs, int destroyMs, Vector3 omenScale, Vector4? color = null)
        => sa.DrawOmen(position, 358, delayMs, destroyMs, omenScale, color ?? Vector4.One);
}

#endregion 绘图函数

#region 标点函数

internal static class MarkerHelper
{
    public static void LocalMarkClear(this ScriptAccessory sa)
    {
        sa.DebugMsg($"删除本地标点。");
        sa.Method.Mark(0xE000000, MarkType.Attack1, true);
        sa.Method.Mark(0xE000000, MarkType.Attack2, true);
        sa.Method.Mark(0xE000000, MarkType.Attack3, true);
        sa.Method.Mark(0xE000000, MarkType.Attack4, true);
        sa.Method.Mark(0xE000000, MarkType.Attack5, true);
        sa.Method.Mark(0xE000000, MarkType.Attack6, true);
        sa.Method.Mark(0xE000000, MarkType.Attack7, true);
        sa.Method.Mark(0xE000000, MarkType.Attack8, true);
        sa.Method.Mark(0xE000000, MarkType.Bind1, true);
        sa.Method.Mark(0xE000000, MarkType.Bind2, true);
        sa.Method.Mark(0xE000000, MarkType.Bind3, true);
        sa.Method.Mark(0xE000000, MarkType.Stop1, true);
        sa.Method.Mark(0xE000000, MarkType.Stop2, true);
        sa.Method.Mark(0xE000000, MarkType.Square, true);
        sa.Method.Mark(0xE000000, MarkType.Circle, true);
        sa.Method.Mark(0xE000000, MarkType.Cross, true);
        sa.Method.Mark(0xE000000, MarkType.Triangle, true);
    }

    public static void MarkClear(this ScriptAccessory sa,
        bool enable = true, bool local = false, bool localString = false)
    {
        if (!enable) return;
        sa.DebugMsg($"接收命令：删除标点");

        if (local)
        {
            if (localString)
                sa.DebugMsg($"[字符模拟] 删除本地标点。");
            else
                sa.LocalMarkClear();
        }
        else
            sa.Method.MarkClear();
    }

    public static void MarkPlayerByIdx(this ScriptAccessory sa, int idx, MarkType marker,
        bool enable = true, bool local = false, bool localString = false)
    {
        if (!enable) return;
        if (localString)
            sa.DebugMsg($"[本地字符模拟] 为{idx}({sa.GetPlayerJobByIndex(idx)})标上{marker}。");
        else
            sa.Method.Mark(sa.Data.PartyList[idx], marker, local);
    }

    public static void MarkPlayerById(this ScriptAccessory sa, uint id, MarkType marker,
        bool enable = true, bool local = false, bool localString = false)
    {
        if (!enable) return;
        if (localString)
            sa.DebugMsg($"[本地字符模拟] 为{sa.GetPlayerIdIndex(id)}({sa.GetPlayerJobById(id)})标上{marker}。");
        else
            sa.Method.Mark(id, marker, local);
    }

    public static int GetMarkedPlayerIndex(this ScriptAccessory sa, List<MarkType> markerList, MarkType marker)
    {
        return markerList.IndexOf(marker);
    }
}

#endregion

#region 调试函数

/// <summary>
/// 调试输出函数集，缓冲消息分批串行输出，每批按 order 升序、同值按接收顺序排列。
/// </summary>
internal static class DebugFunction
{
    private const bool EnableWhiteList = false;
    private const bool EnableBlackList = true;
    private const int FlushDelayMs = 200;
    private const int OutputIntervalMs = 20;

    private static readonly List<string> PrefixWhiteList = [""];
    private static readonly List<string> PrefixBlackList = [""];

    private static readonly List<(int Order, string Content, bool ShowInChatBox)> _buffer = new();
    private static bool _isProcessing;
    private static readonly object _lock = new();

    public static void DebugMsg(this ScriptAccessory sa, string msg,
        int order = 0, bool showInChatBox = true, bool immediate = false,
        [CallerMemberName] string prefix = "")
    {
        if (!TopReborn.Debugging) return;

        if (EnableWhiteList && !PrefixWhiteList.Contains(prefix)) return;
        if (EnableBlackList && PrefixBlackList.Contains(prefix)) return;

        var content = $"[{prefix}] {msg}";

        if (immediate)
        {
            sa.Log.Debug(content);
            if (showInChatBox)
                sa.Method.SendChat($"/e {content}");
            return;
        }

        lock (_lock)
        {
            _buffer.Add((order, content, showInChatBox));
            if (_isProcessing) return;
            _isProcessing = true;
        }
        _ = ProcessQueueAsync(sa);
    }

    private static async Task ProcessQueueAsync(ScriptAccessory sa)
    {
        while (true)
        {
            await Task.Delay(FlushDelayMs);
            List<(int Order, string Content, bool ShowInChatBox)> batch;
            lock (_lock)
            {
                batch = _buffer.ToList();
                _buffer.Clear();
            }

            foreach (var entry in batch.OrderBy(x => x.Order))
            {
                try
                {
                    sa.Log.Debug(entry.Content);
                    if (entry.ShowInChatBox)
                        sa.Method.SendChat($"/e {entry.Content}");
                }
                catch (Exception ex)
                {
                    sa.Log.Error(ex.ToString());
                }
                await Task.Delay(OutputIntervalMs);
            }

            lock (_lock)
            {
                if (_buffer.Count > 0) continue;
                _isProcessing = false;
                return;
            }
        }
    }
}

#endregion 调试函数

#region 特殊函数

internal static class SpecialFunction
{
    public static void SetTargetable(this ScriptAccessory sa, IGameObject? obj, bool targetable)
    {
        if (obj == null || !obj.IsValid())
        {
            sa.Log.Error($"传入的IGameObject不合法。");
            return;
        }
        unsafe
        {
            GameObject* charaStruct = (GameObject*)obj.Address;
            if (targetable)
            {
                if (obj.IsDead || obj.IsTargetable) return;
                charaStruct->TargetableStatus |= ObjectTargetableFlags.IsTargetable;
            }
            else
            {
                if (!obj.IsTargetable) return;
                charaStruct->TargetableStatus &= ~ObjectTargetableFlags.IsTargetable;
            }
        }
        sa.DebugMsg($"SetTargetable {targetable} => {obj.Name} {obj}");
    }

    public static unsafe bool IsMoving(this ScriptAccessory sa)
    {
        FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap* ptr = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap.Instance();
        return ptr is not null && ptr->IsPlayerMoving;
    }

    public static unsafe void ScaleModify(this ScriptAccessory sa, IGameObject? obj, float scale, bool vfxScaled = true)
    {
        sa.Method.RunOnMainThreadAsync(Action);
        void Action()
        {
            if (obj == null) return;
            GameObject* charaStruct = (GameObject*)obj.Address;
            if (!obj.IsValid() || !charaStruct->IsReadyToDraw())
            {
                sa.Log.Error($"传入的IGameObject不合法。");
                return;
            }
            charaStruct->Scale = scale;
            if (vfxScaled)
                charaStruct->VfxScale = scale;

            if (charaStruct->IsCharacter())
                ((BattleChara*)charaStruct)->Character.CharacterData.ModelScale = scale;

            charaStruct->DisableDraw();
            charaStruct->EnableDraw();

            sa.Log.Debug($"ScaleModify => {obj.Name.TextValue} | {obj} => {scale}");
        }
    }

    public static void SetRotation(this ScriptAccessory sa, IGameObject? obj, float radian, bool show = false)
    {
        if (obj == null || !obj.IsValid())
        {
            sa.Log.Error($"传入的IGameObject不合法。");
            return;
        }
        unsafe
        {
            GameObject* charaStruct = (GameObject*)obj.Address;
            charaStruct->SetRotation(radian);
        }
        sa.DebugMsg($"改变面向 {obj.Name.TextValue} | {obj.GameObjectId} => {radian.RadToDeg()}");

        if (!show) return;
        var ownerObj = sa.GetById(obj.GameObjectId);
        if (ownerObj == null) return;
        var dp = sa.DrawGuidance(obj.GameObjectId, 0, 0, 2000, $"改变面向 {obj.Name.TextValue}", sa.Data.DefaultSafeColor, radian, draw: false);
        dp.FixRotation = true;
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
    }

    public static void SetPosition(this ScriptAccessory sa, IGameObject? obj, Vector3 position, bool show = false)
    {
        if (obj == null || !obj.IsValid())
        {
            sa.Log.Error($"传入的IGameObject不合法。");
            return;
        }
        unsafe
        {
            GameObject* charaStruct = (GameObject*)obj.Address;
            charaStruct->SetPosition(position.X, position.Y, position.Z);
        }
        sa.Log.Debug($"改变位置 => {obj.Name.TextValue} | {obj.EntityId} => {position}");

        if (!show) return;
        var dp = sa.DrawCircle(position, 0, 2000, $"传送点 {obj.Name.TextValue}", 0.5f, sa.Data.DefaultSafeColor, draw: false);
        sa.Method.SendDraw(DrawModeEnum.Imgui, DrawTypeEnum.Circle, dp);
    }

    private static unsafe void SetRenderFlags(VisibilityFlags* flagsPtr, VisibilityFlags value) => *flagsPtr = value;
    private static unsafe void SetRenderFlags(int* flagsPtr, VisibilityFlags value) => *flagsPtr = (int)value;

    public static unsafe void WriteVisible(this ScriptAccessory sa, IGameObject? actor, bool visible)
    {
        const VisibilityFlags VISIBLE_FLAG = VisibilityFlags.None;
        const VisibilityFlags INVISIBILITY_FLAG = VisibilityFlags.Model;
        try
        {
            var flagsPtr = &((GameObject*)actor?.Address)->RenderFlags;
            SetRenderFlags(flagsPtr, visible ? VISIBLE_FLAG : INVISIBILITY_FLAG);
        }
        catch (Exception e)
        {
            sa.Log.Error(e.ToString());
            throw;
        }
    }

    public static unsafe void AlphaModify(this ScriptAccessory sa, IGameObject? obj, float alpha,
        Func<float, bool>? shouldModify = null)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        sa.Method.RunOnMainThreadAsync(Action);
        void Action()
        {
            if (obj == null) return;

            Character* charaStruct = (Character*)obj.Address;
            if (!obj.IsValid() || !charaStruct->IsReadyToDraw())
            {
                sa.Log.Error($"传入的IGameObject不合法。");
                return;
            }

            if (!charaStruct->IsCharacter())
            {
                sa.Log.Error($"传入的IGameObject不是Character，无法修改透明度。");
                return;
            }

            if (shouldModify != null && !shouldModify(charaStruct -> Alpha))
                return;

            charaStruct->Alpha = alpha;
            sa.DebugMsg($"AlphaModify => {obj.Name.TextValue} | {obj} => {alpha}");
        }
    }

    public static unsafe void Redraw(this ScriptAccessory sa, IGameObject? obj)
    {
        sa.Method.RunOnMainThreadAsync(Action);
        void Action()
        {
            if (obj == null) return;
            GameObject* charaStruct = (GameObject*)obj.Address;
            if (!obj.IsValid() || !charaStruct->IsReadyToDraw())
            {
                sa.Log.Error($"传入的IGameObject不合法。");
                return;
            }

            charaStruct->DisableDraw();
            charaStruct->EnableDraw();
        }
    }
}

#endregion 特殊函数

#endregion 函数集
