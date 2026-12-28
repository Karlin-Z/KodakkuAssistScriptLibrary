// 按指南整合五阶段绘制与指路；技能覆盖与取舍见同目录整合说明.md
#nullable disable
// 基于原作者脚本整合。原始来源和技能采用规则见同目录《整合说明.md》。
#nullable enable annotations
#nullable disable warnings
using Dalamud.Plugin.Services;
using Dalamud.Utility.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.STD.Helper;
using KodakkuAssist.Data;
using KodakkuAssist.Extensions;
using KodakkuAssist.Module.Draw;
using KodakkuAssist.Module.Draw.Manager;
using KodakkuAssist.Module.GameEvent;
using KodakkuAssist.Module.GameEvent.Struct;
using KodakkuAssist.Module.GameEvent.Types;
using KodakkuAssist.Module.GameOperate;
using KodakkuAssist.Script;
using Lumina.Data.Parsing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace KodakkuScripts.DancingMad;
[ScriptType(name: "妖星乱舞绝境战 P1-P5 整合版", territorys: [1363], guid: "7683ff42-5a9b-4987-a4f4-7f148597b19b", version: "1.0.1.4", author: "Cicero 灵视 & Codaaaaaa & Usami & RyougiMio & Errer", note: "作者ID先后无意义，要是使用此脚本，请避免和其它妖星脚本一同启用。", updateInfo: "1.0.1.4：P3一运准备信号超时后，补发可验证的坦克拉怪指路；夜音分散回退使用缓存的原始火组身份。")]
public class DancingMadIntegrated : IDisposable
{
#region 用户设置：通用 → P1 → P2 → P3 → P4 → P5
    // 通用与调试设置
    private static volatile bool _enablePrompts = true;
    private static volatile bool _enableVanillaTts = true;
    private static volatile bool _enableDailyRoutinesTts;
    internal static readonly Vector4 UnifiedGuidanceColor = new(0f, 1f, 1f, 1f);
    internal static bool EnablePrompts => _enablePrompts;
    internal static bool EnableVanillaTts => _enableVanillaTts;
    internal static bool EnableDailyRoutinesTts => _enableDailyRoutinesTts;

    [UserSetting("通用 启用文字提示")]
    public bool enablePrompts { get => _enablePrompts; set => _enablePrompts = value; }

    [UserSetting("通用 启用原生TTS")]
    public bool enableVanillaTts { get => _enableVanillaTts; set => _enableVanillaTts = value; }

    [UserSetting("通用 启用Daily Routines TTS (需要安装并启用Daily Routines插件!)")]
    public bool enableDailyRoutinesTts { get => _enableDailyRoutinesTts; set => _enableDailyRoutinesTts = value; }

    [UserSetting("通用 机制方向的颜色")]
        public ScriptColor colourOfDirectionIndicators { get; set; } = new() { V4 = new Vector4(1,1,0, 1) }; // Yellow by default.

    [UserSetting("通用 高度危险攻击的颜色")]
        public ScriptColor colourOfExtremelyDangerousAttacks { get; set; } = new() { V4 = new Vector4(1,0,0,1) }; // Red by default.

    [UserSetting("通用 启用搞怪")]
    public bool enableShenanigans { get; set; } = false;

    public PartyTestChannels partyTestChannel { get; set; } = PartyTestChannels.默语频道_仅自己可见;

    [UserSetting("通用 团灭后清除目标标记")]
    public bool clearSignsAfterWipe { get; set; } = false;

    [UserSetting("通用 为呼啦啦爆炎、扩大大冰封和劈啪啪暴雷启用技能特效屏蔽")]
    public bool enableAnimationBlockade { get; set; } = true;

    [UserSetting("通用 技能特效屏蔽的方法")]
    public AnimationBlockadeModes animationBlockadeMode { get; set; } = AnimationBlockadeModes.传统方法_改变透明施法者的可见性;

    [UserSetting("通用 连环环陷阱状态消失前的绘制持续时间(秒)")]
    public double doubleTroubleTrapDuration { get; set; } = 5;

        public bool enableDebugLogging { get; set; } = false;

        public bool skipPhaseChecks { get; set; } = false;

        public bool preserveDrawingsWhileSwitchingPhase { get; set; } = false;

    // P1 设置
    public bool P1Guide_DebugLog { get => P1Guide_DebugEnabled; set => P1Guide_DebugEnabled = value; }

    [UserSetting("P1_神像1攻略")]
    public P1Guide_XuanHuHuGuideMode P1Guide_XuanHuHuMode { get; set; } = P1Guide_XuanHuHuGuideMode.固定半场;

    [UserSetting("P1_神像2攻略")]
    public P1Guide_BigIceSealGuideMode P1Guide_BigIceSealMode { get; set; } = P1Guide_BigIceSealGuideMode._1A四人分摊_MT组上半场;

    [UserSetting("P1_神像2指路_双T是否交换位置 只影响'斜角黑泥'和'_1A四人分摊_MT组上半场'")]
    public P1Guide_BigIceSealMtUpperHalfTankMode P1Guide_BigIceSealMtUpperHalfTank { get; set; } = P1Guide_BigIceSealMtUpperHalfTankMode.不交换分组_MT上半场;

    [UserSetting("P1_神像3箭头攻略")]
    public P1Guide_Statue3ArrowGuideMode P1Guide_Statue3ArrowMode { get; set; } = P1Guide_Statue3ArrowGuideMode.方逆;

    [UserSetting("P1_神像3_睡眠魅惑攻略")]
    public P1Guide_Statue3TetherGuideMode P1Guide_Statue3TetherMode { get; set; } = P1Guide_Statue3TetherGuideMode.全固定;

    // P2 设置
    [UserSetting("P2 遗弃末世 解法")]
        public Phase2Sub2_Strats phase2sub2_strat { get; set; } = Phase2Sub2_Strats.原版;

    [UserSetting("P2 遗弃末世 指路 在偶数轮为咏唱危机·波动(扇形)的位置绘制辅助线")]
        public bool phase2sub2_spellwaveAuxiliaryLines { get; set; } = false;

    [UserSetting("P2 遗弃末世 绘制的视觉类型")]
        public Phase2Sub2_DrawingTypes phase2sub2_drawingType { get; set; } = Phase2Sub2_DrawingTypes.作者推荐_圆形ImGui_其余VFX;

    [UserSetting("P2 遗弃末世 咏唱危机 塔判定前的绘制持续时间(秒,最多7)")]
        public double phase2sub2_drawingDuration { get; set; } = 5;

    [UserSetting("P2 遗弃末世 咏唱危机 仅绘制咏唱危机·波动(扇形)")]
        public bool phase2sub2_spellwaveOnly { get; set; } = false;

    [UserSetting("P2 遗弃末世 为塔的位置绘制辅助线")]
        public bool phase2sub2_towerAuxiliaryLines { get; set; } = false;

    [UserSetting("P2 遗弃末世 辅助线的颜色")]
        public ScriptColor phase2sub2_colourOfAuxiliaryLines { get; set; } = new() { V4 = new Vector4(0,1,1, 1) }; // Blue by default.

    // P3 设置
    [UserSetting("P3 深层痛楚(一运) 启用坦克LB解法")]
    public bool phase3sub2_tankLimitBreakStrat { get; set; } = true;

    [UserSetting("P3 深层痛楚(一运) 究极冲击波的解法")]
    public Phase3Sub2_UltimaBlasterStrats phase3sub2_ultimaBlasterStrat { get; set; } = Phase3Sub2_UltimaBlasterStrats.与预兆的顺逆相反;

    [UserSetting("启用方法设置中带*的特殊功能")]
    public static bool P3Guide_SpecialMode { get; set; } = false;

    [UserSetting("P3A1 - 一运深层痛楚策略")]
    public static P3Guide_BoAStgEnum P3Guide_BoAStg { get; set; } = P3Guide_BoAStgEnum.TLB_拉火水晶_夜音;

    [UserSetting("P3B1 - 二运黑洞指挥模式")]
    public static bool P3Guide_P3B1CaptainMode { get; set; } = false;

    public static bool P3Guide_P3B1CaptainModeDevHelper { get; set; } = true;

    [UserSetting("P3B1 - 二运黑洞指示线颜色")]
    public ScriptColor P3Guide_BhConnLineColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 1.0f, 0f, 1.0f)
    };

    [UserSetting("P3B1 - 二运黑洞指挥模式标点优先级")]
    public static P3Guide_BhPriStgEnum P3Guide_BhMarkPriority { get; set; } = P3Guide_BhPriStgEnum.HDT;

    [UserSetting("P3B1 - 二运黑洞策略")]
    public static P3Guide_BhStgEnum P3Guide_BhStg { get; set; } = P3Guide_BhStgEnum.一人一根线;

    [UserSetting("P3B2 - 冰封初始黄圈引导策略")]
    public static P3Guide_BlizStgEnum P3Guide_BlizStg { get; set; } = P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH;

    [UserSetting("P3B2 - 以凯夫卡所在方位为北")]
    public static bool P3Guide_BlizKefkaIsNorth { get; set; } = true;

    // P4 设置
    [UserSetting("P4 混沌之炎与混沌之水 仅绘制自身的引导范围")]
    public bool phase4_disableStrayBaitOnOthers { get; set; } = true;

    [UserSetting("-----全局设置-----")]
    public bool P4Guide______Global_Settings_____ { get; set; } = true;

    [UserSetting("鸳鸯锅标记")]
    public bool P4Guide_EnableP4HotpotMarks { get; set; } = false;

    [UserSetting("后续机制标记")]
    public bool P4Guide_EnableP4LaterMarks { get; set; } = false;

    [UserSetting("P4真假预测播报(Off关闭 Echo默语 Party小队频道)")]
    public P4Guide_P4PlanMessageMode P4Guide_PlanMessageMode { get; set; } = P4Guide_P4PlanMessageMode.Off;

    public bool P4Guide_DeveloperMode { get; set; } = false;

    // P5 设置
    [UserSetting("启用遗弃末世顺时针圆弧指路")]
    public bool P5Draw_EnableForsakenGuide { get; set; } = true;

    [UserSetting("-----地火步进圈-----")]
    public bool P5Draw______Fire_Settings_____ { get; set; } = true;

    [UserSetting("启用步进圈绘制")]
    public bool P5Draw_EnableFireDraw { get; set; } = true;

    [UserSetting("提前显示（读条结束前多少ms开始画）")]
    public int P5Draw_AdvanceDrawMs { get; set; } = 1500;

    [UserSetting("启用地火安全点引导")]
    public bool P5Draw_EnableFireSafeGuide { get; set; } = true;

    [UserSetting("地火安全点方向")]
    public P5Draw_FireSafeStrategy P5Draw_FireSafeDirection { get; set; } = P5Draw_FireSafeStrategy.Auto;

    [UserSetting("地火安全点颜色")]
    public ScriptColor P5Draw_FireSafeColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0f, 1f, 0.4f, 1f)
    };

    [UserSetting("地火路线颜色")]
    public ScriptColor P5Draw_FireRouteColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0f, 1f, 1f, 1f)
    };

    public bool P5Draw_FireSafeDebug { get; set; } = false;

    [UserSetting("-----钢铁/月环（二选一的灾祟）-----")]
    public bool P5Draw______SteelDonut_Settings_____ { get; set; } = true;

    [UserSetting("启用钢铁月环绘制")]
    public bool P5Draw_EnableSteelDonut { get; set; } = true;

    [UserSetting("-----地水（矩形AOE）-----")]
    public bool P5Draw______Water_Settings_____ { get; set; } = true;

    [UserSetting("启用地水绘制")]
    public bool P5Draw_EnableWater { get; set; } = true;

    [UserSetting("地水颜色")]
    public ScriptColor P5Draw_WaterColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 1.0f, 0.0f, 0.35f)
    };

    [UserSetting("-----洪水2穿1安全点-----")]
    public bool P5Draw______FloodSafe_Settings_____ { get; set; } = true;

    [UserSetting("启用洪水2穿1安全点")]
    public bool P5Draw_EnableFloodSafe { get; set; } = true;

    [UserSetting("洪水安全点最大距离（米）")]
    public float P5Draw_FloodMaxDist { get; set; } = 8f;

    [UserSetting("启用洪水中间节点")]
    public bool P5Draw_EnableFloodMidNode { get; set; } = true;

    [UserSetting("洪水路线底色")]
    public ScriptColor P5Draw_FloodRouteInactiveColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0.35f, 0.35f, 0.35f, 0.65f)
    };

    [UserSetting("洪水路线起点颜色")]
    public ScriptColor P5Draw_FloodRouteStartColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0f, 1f, 1f, 1f)
    };

    [UserSetting("洪水路线中转颜色")]
    public ScriptColor P5Draw_FloodRouteMidColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0f, 1f, 0.4f, 1f)
    };

    [UserSetting("洪水路线终点颜色")]
    public ScriptColor P5Draw_FloodRouteFinalColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0f, 1f, 0f, 1f)
    };

    public bool P5Draw_FloodDebug { get; set; } = false;

    [UserSetting("-----咏唱中分散圈-----")]
    public bool P5Draw______CastSpread_Settings_____ { get; set; } = true;

    [UserSetting("启用咏唱中分散圈")]
    public bool P5Draw_EnableCastSpread { get; set; } = true;

    [UserSetting("咏唱中分散圈颜色")]
    public ScriptColor P5Draw_CastSpreadColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 1.0f, 0.0f, 0.35f)
    };

    [UserSetting("-----三星踩塔指路-----")]
    public bool P5Draw______Tower_Settings_____ { get; set; } = true;

    [UserSetting("启用三星踩塔指路")]
    public bool P5Draw_EnableTowerGuide { get; set; } = true;

    [UserSetting("踩塔只指路自己")]
    public bool P5Draw_TowerGuideSelfOnly { get; set; } = true;

    [UserSetting("踩塔头部标记")]
    public bool P5Draw_TowerEnableMark { get; set; } = false;

    public bool P5Draw_TowerDebug { get; set; } = false;

    [UserSetting("踩塔分配最大等待ms")]
    public int P5Draw_TowerAssignMaxWaitMs { get; set; } = 2500;

    [UserSetting("-----颜色-----")]
    public bool P5Draw______Color_Settings_____ { get; set; } = true;

    [UserSetting("地火危险色")]
    public ScriptColor P5Draw_FireDangerColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 0.3f, 0.0f, 0.35f)
    };

    [UserSetting("钢铁危险色")]
    public ScriptColor P5Draw_SteelColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 0.0f, 0.0f, 0.35f)
    };

    [UserSetting("月环安全色（内圈）")]
    public ScriptColor P5Draw_DonutSafeColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(0.0f, 1.0f, 0.0f, 0.25f)
    };

    [UserSetting("月环危险色（外圈）")]
    public ScriptColor P5Draw_DonutDangerColor { get; set; } = new ScriptColor
    {
        V4 = new Vector4(1.0f, 0.0f, 0.0f, 0.35f)
    };

#endregion 用户设置

#region 灵视版基础脚本与范围绘制
    public const string scriptNotes = """
            妖星乱舞绝境战的脚本。脚本应该算是...完工了?
            和灵视以往的作品不同,这次可能不会为妖星乱舞绝境战制作一个包含全程绘制与指路的全能型脚本。此脚本仅提供P1到P4的绘制,P2遗弃末世全程和P3深层痛楚(一运)究极冲击波的指路。
            完整的妖星乱舞绝境战可达鸭体验将由数个不同作者的作品组成,包括但不限于如下作者(按副本阶段排序):
                Coda - P1的指路。
                Usami - P3的指路。
                RyougiMio - P4的指路与小队指挥。
                Errer - P5的绘制与指路。
            此脚本将是灵视最后一个作品,灵视即将收手退休。也许灵视会在未来回归,但短期内将不再制作新的脚本。感谢陪伴!
            
            P1技能特效屏蔽需要在用户设置中手动启用。目前提供两种不同的方法,以缓解当前可达鸭版本的绘制丢失问题:
                传统方法 - 即改变透明施法者的可见性。该方法不会丢失绘制,但极其不建议与其他任何提供相似功能的科技同时运行。
                引擎方法 - 即根据handle移除指定特效。该方法目前有丢失绘制的报告,正在着手修复与优化。该方法可以与其他提供相似功能的科技同时运行。
            
            P2遗弃末世的指路仅支持"融合优化 2222预分组 闲人固定"这一种攻略,对于奇数轮的站位支持原版站位与近战优化站位。
            "融合优化 2222预分组 闲人固定"原版: https://docs.qq.com/doc/DTFBPRkJ0bVFoeGVV
            "融合优化 2222预分组 闲人固定"近战优化:  https://nga.178.com/read.php?tid=46952827
            除此之外,闲人组的位置分配仅支持"坦克治疗在左,DPS在右,面向Boss近战在上,远程在下",末尾引导消灭之脚的位置仅支持正北。
            需要指出的是,对于第1轮A组的位置分配,咏唱危机·驱动(分摊)跟随机制开始时的同组成员。
            对于第4轮B组的位置分配,根据机制开始时的分组,咏唱危机·散碎(分散)与咏唱危机·波动(扇形)一定各有一名近战与远程,因此按照面向Boss近战在上,远程在下分配。
            所有P2遗弃末世指路的坐标和ACT触发器"宝宝椅"保持完全统一。
            最后,需要注意的是,由于遗弃末世这一机制的复杂性,任何队员在此机制的任何时间节点处理机制错误都将导致指路不生效或者异常。
            如果指路不适配你采用的攻略,可以在方法设置中将相关的指路关闭。所有指路方法均标注有"(指路)"后缀。
            
            支持进行小队排序测试,可以在聊天框中输入/e kdmutest来检查小队排序是否正确。
            输入/e kdmuclear清除小队排序测试产生的目标标记。

            如果在使用过程中遇到了异常,请先检查可达鸭本体与脚本是否都更新到了最新版本,小队职能是否已正确设置,异常是否可以稳定复现。
            如果上述三点都没有问题,请带着A Realm Recorded插件的录像文件在可达鸭Discord内联系@_publius_cornelius_scipio_反馈异常。
            
            特别致谢(按副本阶段排序):
                Karlin - 提供了两种技能特效屏蔽的实现,还紧急加班做好了绘制淡出与屏蔽技能特效的代码轮子,not all heroes wear capes.
                RyougiMio - 提供了大量P2遗弃末世的绘制数据。
                阿洛 - 提供了P2遗弃末世全部的指路坐标,以及大量见解。
                南云铁虎 - 提供了大量P2与P3的绘制数据。
                莫灵喵 - 提供了大量P4的绘制数据。
                以及每一位录像提供者,出于隐私保护的目的没有列出常用名。
            
            
            
            社会的确是一种契约。...因为它并不是一种仅服务于短暂易逝的粗浅动物性存在的合伙契约。
            它是关于一切科学的合伙契约,是关于一切艺术的合伙契约,是关于每一种美德,关于一切完善(过程)的合伙契约。
            由于这样一种合伙契约的目标无法在数代人之内实现,它(便)不仅仅是生者之间的合伙契约,而是生者,逝者以及尚未出生者之间的合伙契约。
            ......
            偏见在紧急情况下可以立即发挥作用;它将人的思想预先引导到一条稳定的智慧与美德之路上,使人在做决定时不再犹豫不决,怀疑一切,迷惘困惑,迟迟不付诸行动。
            偏见使人的德性成为他的习惯,而不是一连串孤立的行为。通过正当的偏见,人的义务便成为其本性的一部分。
            
            ——埃德蒙·伯克,《法国革命论》,1790年
            """;














    // ----- Major Phase 1 -----
    // ----- End Of Major Phase 1 -----
    // ----- Major Phase 2 -----







    // ----- End Of Major Phase 2 -----
    // ----- Major Phase 3 -----


    // ----- End Of Major Phase 3 -----
    // ----- Major Phase 4 -----


    // ----- End Of Major Phase 4 -----
    private volatile int majorPhase=1;
    private volatile int phase=1;
    /*

        Major Phase 1:

            Phases are separated by Graven Image.
            阶段由众神之像分隔。
        
        Major Phase 2:

            Phase 1 - (~,Forsaken 遗弃末世)
            Phase 2 - [Forsaken 遗弃末世,Light of Judgment 制裁之光)
            Phase 3 - [Light of Judgment 制裁之光,~)
            
        Major Phase 3:

            Phase 1 - (~,Bowels of Agony 深层痛楚)
            Phase 2 - [Bowels of Agony 深层痛楚,Earthquake 地震)
            Phase 3 - [Earthquake 地震,~)
            
        Major Phase 4:

            No phase separation.
            无阶段分隔。
            
        Major Phase 5:
        
            I'm retired! For now :D
            我退休了!

        */
    private volatile bool fakeFlagrantFire = false;
    private System.Threading.AutoResetEvent flagrantFireObfuscationSemaphore = new System.Threading.AutoResetEvent(false);
    private HashSet<ulong> partyMembersWithFlagrantFire = new HashSet<ulong>();
    private volatile bool stackFlagrantFireIcon = false;
    private System.Threading.AutoResetEvent flagrantFireIconSemaphore = new System.Threading.AutoResetEvent(false);
    // ----- Major Phase 1 -----
    private volatile int phase1sub2_mysteryMagicCounter = 0;
    private System.Threading.AutoResetEvent phase1sub2_waveCannonSemaphore = new System.Threading.AutoResetEvent(false);
    private volatile bool phase1sub3_isFirstHalf = true;
    // ----- End Of Major Phase 1 -----
    // ----- Major Phase 2 -----
    private Phase2Sub2_IconTypes[] phase2sub2_iconType=Enumerable.Range(0,8).Select(i=>Phase2Sub2_IconTypes.UNKNOWN).ToArray();
    private volatile int phase2sub2_iconUpdateCounter=0;
    private System.Threading.AutoResetEvent[] phase2sub2_roundSemaphore=Enumerable.Range(0,7).Select(i=>new System.Threading.AutoResetEvent(false)).ToArray();
    private volatile int phase2sub2_pathOfLightCounter=0; // Its read-write lock is PHASE2_SUB2_PATH_OF_LIGHT_COUNTER_LOCK.
    private List<int> phase2sub2_groupA=new List<int>();
    private volatile int initialLeftStack=-1,initialRightStack=-1;
    private List<int> phase2sub2_groupB=new List<int>();
    private volatile int initialUpperFan=-1,initialUpperSpread=-1;
    private int[] phase2sub2_discretizedTowerGap=Enumerable.Range(0,9).Select(i=>-1).ToArray();
    private volatile int phase2sub2_towerCounter=0;
    private volatile int phase2sub2_discretizedPositionOfLastTower=-1;
    private System.Threading.AutoResetEvent phase2sub2_discretizedTowerGap1Semaphore=new System.Threading.AutoResetEvent(false);
    private System.Threading.AutoResetEvent phase2sub2_discretizedTowerGap2Semaphore=new System.Threading.AutoResetEvent(false);
    private volatile bool isFuturesEnd=false;
    private volatile int phase2sub2_allThingsEndingCounter=0; // Its read-write lock is PHASE2_SUB2_ALL_THINGS_ENDING_COUNTER_LOCK.
    private System.Threading.AutoResetEvent phase2sub2_allThingsEndingSemaphore=new System.Threading.AutoResetEvent(false);
    private volatile int phase2sub3_trineCounter=0; // Its read-write lock is PHASE2_SUB3_TRINE_COUNTER_LOCK.
    // ----- End Of Major Phase 2 -----
    // ----- Major Phase 3 -----
    private Vector3 phase3sub2_fireCrystalPosition = ARENA_CENTER;
    private System.Threading.AutoResetEvent phase3sub2_fireCrystalSemaphore = new System.Threading.AutoResetEvent(false);
    private volatile int phase3sub2_infernoCounter = 2;
    private Vector3 phase3sub2_waterCrystalPosition = ARENA_CENTER;
    private System.Threading.AutoResetEvent phase3sub2_waterCrystalSemaphore = new System.Threading.AutoResetEvent(false);
    private volatile int phase3sub2_tsunamiCounter = 2;
    private Vector3 phase3sub2_windCrystalPosition = ARENA_CENTER;
    private bool[] phase3sub2_shouldFaceBoss = Enumerable.Range(0, 8).Select(i => false).ToArray();
    private volatile int phase3sub2_ultimaBlasterCounter = 0; // Its read-write lock is PHASE3_SUB2_ULTIMA_BLASTER_COUNTER_LOCK.
    private volatile int phase3sub2_firstUltimaBlasterPosition = -1;
    private volatile bool phase3sub2_baitClockwise = false;
    private ConcurrentDictionary<ulong, int> phase3sub3_blackHoleDrawingCounter = new ConcurrentDictionary<ulong, int>();
    private volatile int phase3sub3_nothingnessCounter = 0;
    private List<Vector3> phase3sub3_stackPositions = new List<Vector3>();
    private System.Threading.AutoResetEvent phase3sub3_bigBangSemaphore = new System.Threading.AutoResetEvent(false);
    // ----- End Of Major Phase 3 -----
    // ----- Major Phase 4 -----
    private volatile bool phase4_fakeNeoExdeathAction = false;
    private volatile bool phase4_fakeChaosAction = false;
    private bool[] phase4_isFakeStrayFlames = Enumerable.Range(0, 8).Select(i => false).ToArray();
    private bool[] phase4_isFakeStraySpray = Enumerable.Range(0, 8).Select(i => false).ToArray();
    private volatile int phase4_statusWithDurationCounter = 0;
    private bool[] phase4_isBeyondDeath = Enumerable.Range(0, 8).Select(i => false).ToArray();
    private volatile int phase4_statusWithoutDurationCounter = 0;
    private bool[] phase4_isWhiteWound = Enumerable.Range(0, 8).Select(i => false).ToArray();
    // ----- End Of Major Phase 4 -----
    private const int COMMON_INTERVAL=2500;
    private const int MAXIMUM_DURATION=7200000;
    private const int VISIBILITY_RECOVERY_DELAY = 125;
    private const double COMMON_DEVIATION=1;
    private const int SHENANIGAN_DELAY = 5000;
    private const int SHENANIGAN_DURATION = 10000;
    private const int PARTY_TEST_DURATION = 20000;
    private static readonly Vector3 ARENA_CENTER=new Vector3(100,0,100);
    private const int ARENA_RADIUS = 20;
    private static readonly Vector3 PHASE2_SUB2_RAW_TOWER_POSITION=new Vector3(100,0,92);
    private const int PHASE2_SUB2_TOWER_RADIUS=4;
    private readonly object PHASE2_SUB2_PATH_OF_LIGHT_COUNTER_LOCK=new object();
    private readonly object PHASE2_SUB2_ALL_THINGS_ENDING_COUNTER_LOCK=new object();
    private static ImmutableList<bool> phase2sub2_isGroupARound=[false,
                                                            true,
                                                            true,
                                                            true,
                                                            false,
                                                            false,
                                                            false,
                                                            false,
                                                            true];
    // Thank Locria Sonata for the precise coordinates!
    // I manually converted the coordinates into the north-tower case in order to make them work in Kodakku.
    // Vanilla odd round: https://www.geogebra.org/calculator/ngbbj9uy
    private static readonly Vector3 PHASE2_SUB2_ODD_LEFT_STACK=new Vector3(106.3f,0,95.3f);
    private static readonly Vector3 PHASE2_SUB2_ODD_FAN=new Vector3(105.66f,0,90.84f);
    private static readonly Vector3 PHASE2_SUB2_ODD_TANK=new Vector3(108.8f,0,97.5f);
    private static readonly Vector3 PHASE2_SUB2_ODD_HEALER=new Vector3(105.66f,0,88.34f);
    private static readonly Vector3 PHASE2_SUB2_ODD_RIGHT_STACK=new Vector3(91.81f,0,96.34f);
    private static readonly Vector3 PHASE2_SUB2_ODD_SPREAD=new Vector3(97.8f,0,93.5f);
    private static readonly Vector3 PHASE2_SUB2_ODD_MELEE_DPS=new Vector3(91.3f,0,97.66f);
    private static readonly Vector3 PHASE2_SUB2_ODD_RANGED_DPS=new Vector3(90.41f,0,96.55f);
    // Uptime odd round: https://www.geogebra.org/calculator/axpzzery
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_LEFT_STACK=new Vector3(104.95f,0,95.05f);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_FAN=new Vector3(108,0,92);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_TANK=new Vector3(102.45f,0,97.55f);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_HEALER=new Vector3(109,0,91);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_RIGHT_STACK=new Vector3(94.34f,0,97.84f);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_SPREAD=new Vector3(91.87f,0,91.87f);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_MELEE_DPS=new Vector3(97.35f,0,97.75f);
    private static readonly Vector3 PHASE2_SUB2_UPTIME_ODD_RANGED_DPS=new Vector3(97.75f,0,97.35f);
    // Even round: https://www.geogebra.org/calculator/bp2wxkdh
    private static readonly Vector3 PHASE2_SUB2_EVEN_LEFT_FAN=new Vector3(109.51f,0,93.73f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_RIGHT_FAN=new Vector3(108.3f,0,91.48f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_LEFT_SPREAD=new Vector3(95.29f,0,92.28f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_RIGHT_SPREAD=new Vector3(91.31f,0,96.78f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_TANK=new Vector3(101.9f,0,103.5f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_HEALER=new Vector3(103.2f,0,97.6f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_MELEE_DPS=new Vector3(96.03f,0,103.55f);
    private static readonly Vector3 PHASE2_SUB2_EVEN_RANGED_DPS=new Vector3(96.8f,0,97.6f);
    private readonly object PHASE2_SUB3_TRINE_COUNTER_LOCK=new object();
    private readonly object PHASE3_SUB2_ULTIMA_BLASTER_COUNTER_LOCK = new object ();
    public enum PartyTestChannels
    {
        不发送到任何频道,
        默语频道_仅自己可见,
        小队频道_所有队员可见
    }

    public enum AnimationBlockadeModes
    {
        传统方法_改变透明施法者的可见性,
        引擎方法_根据handle移除指定特效
    }

    public enum Phase2Sub2_IconTypes {
            
            FAN,
            SPREAD,
            STACK,
            UNKNOWN

        }

    public enum Phase2Sub2_Strats {
            
            原版,
            奇数轮近战优化_偶数轮不变

        }

    public enum Phase2Sub2_DrawingTypes {
            
            默认,
            全VFX,
            作者推荐_圆形ImGui_其余VFX,
            全ImGui

        }

    public enum Phase3Sub2_UltimaBlasterStrats
    {
        与预兆的顺逆相反,
        固定顺时针,
        固定逆时针
    }

    private void InitBase(ScriptAccessory accessory)
    {
        if (clearSignsAfterWipe)
        {
            accessory.Method.MarkClear();
        }

        VariableAndSemaphoreInitialization();
        if (enableShenanigans)
        {
            shenaniganSemaphore.Set();
        }
    }

    private void VariableAndSemaphoreInitialization() {

            majorPhase=1;
            phase=1;
            
            fakeFlagrantFire=false;
            flagrantFireObfuscationSemaphore.Reset();
            partyMembersWithFlagrantFire.Clear();
            stackFlagrantFireIcon=false;
            flagrantFireIconSemaphore.Reset();
            
            // ----- Major Phase 1 -----
            
            phase1sub2_mysteryMagicCounter=0;
            phase1sub2_waveCannonSemaphore.Reset();

            phase1sub3_isFirstHalf=true;

            // ----- End Of Major Phase 1 -----

            // ----- Major Phase 2 -----

            for(int i=0;i<phase2sub2_iconType.Length;++i)phase2sub2_iconType[i]=Phase2Sub2_IconTypes.UNKNOWN;
            phase2sub2_iconUpdateCounter=0;
            for(int i=0;i<phase2sub2_roundSemaphore.Length;++i)phase2sub2_roundSemaphore[i].Reset();
            phase2sub2_pathOfLightCounter=0;
            phase2sub2_groupA.Clear();
            initialLeftStack=-1;initialRightStack=-1;
            phase2sub2_groupB.Clear();
            for(int i=0;i<phase2sub2_discretizedTowerGap.Length;++i)phase2sub2_discretizedTowerGap[i]=-1;
            phase2sub2_towerCounter=0;
            phase2sub2_discretizedPositionOfLastTower=-1;
            phase2sub2_discretizedTowerGap1Semaphore.Reset();
            phase2sub2_discretizedTowerGap2Semaphore.Reset();
            isFuturesEnd=false;
            phase2sub2_allThingsEndingCounter=0;
            phase2sub2_allThingsEndingSemaphore.Reset();
            
            phase2sub3_trineCounter=0;

            // ----- End Of Major Phase 2 -----

            // ----- Major Phase 3 -----

            phase3sub2_fireCrystalPosition=ARENA_CENTER;
            phase3sub2_fireCrystalSemaphore.Reset();
            phase3sub2_infernoCounter=2;
            phase3sub2_waterCrystalPosition=ARENA_CENTER;
            phase3sub2_waterCrystalSemaphore.Reset();
            phase3sub2_tsunamiCounter=2;
            phase3sub2_windCrystalPosition=ARENA_CENTER;
            for(int i=0;i<phase3sub2_shouldFaceBoss.Length;++i)phase3sub2_shouldFaceBoss[i]=false;
            phase3sub2_ultimaBlasterCounter=0;
            phase3sub2_firstUltimaBlasterPosition=-1;
            phase3sub2_baitClockwise=false;
            
            phase3sub3_blackHoleDrawingCounter.Clear();
            phase3sub3_nothingnessCounter=0;
            phase3sub3_stackPositions.Clear();
            phase3sub3_bigBangSemaphore.Reset();

            // ----- End Of Major Phase 3 -----
            
            // ----- Major Phase 4 -----

            phase4_fakeNeoExdeathAction=false;
            phase4_fakeChaosAction=false;
            for(int i=0;i<phase4_isFakeStrayFlames.Length;++i)phase4_isFakeStrayFlames[i]=false;
            for(int i=0;i<phase4_isFakeStraySpray.Length;++i)phase4_isFakeStraySpray[i]=false;
            phase4_statusWithDurationCounter=0;
            for(int i=0;i<phase4_isBeyondDeath.Length;++i)phase4_isBeyondDeath[i]=false;
            phase4_statusWithoutDurationCounter=0;
            for(int i=0;i<phase4_isWhiteWound.Length;++i)phase4_isWhiteWound[i]=false;
            
            // ----- End Of Major Phase 4 -----

        }

    private System.Threading.AutoResetEvent shenaniganSemaphore = new System.Threading.AutoResetEvent(false);
    private static ImmutableList<string> quotes = ["问候约旦河的河畔,以及锡安倾倒的高塔...", "坟冢之上,风呼啸而过。", "奴隶不是铺就你道路的砖石,他们也不是你救赎历史中的章节。", "主啊,你造我们是为了你,我们的心如不安息在你怀中,便不会安宁。", "不!我还活着!我将永远活着!我心中有些东西是永远不会死去的!", "生者不当座上宾,死者却做棺中人。", "凡持剑的,必死在剑下。", "任何地方的不公不义,都威胁着所有的公平正义。", "我至死也未能见到照耀我祖国的曙光。", "我生在了一个善良的世界,全心全意地爱着它。我死在了一个邪恶的世界,离别时刻无话可说。", "你不能用痛苦养育一个人,也无法用怒火来让他饱腹。", "\"我们已经通过了!\"", "野牛惨遭屠戮,村民享其残躯。", "引火上身的人早晚会意识到灼痛的感觉会与暖身的温度伴随而至。", "流沙之上,大厦将倾。", "忠诚笃实的人,将满渥福祉。", "她凄然地笑着,遁入了无尽的夜空。", "目的为手段赋予了正义,但总得有什么为目的赋予正义。", "信士接连倒下,蒙昧之祸四散蔓延。", "为了保卫沙中之砾,他们流干了最后一滴血。", "历史就是人类努力回想起理想的过程。\n——埃蒙·德·瓦莱拉, 1929", "让我们致力于希腊人在很多很多年前就曾写下的内容: 驯服人的野蛮并创造这个世界的温雅生活。\n——罗伯特·F·肯尼迪, 1968", "昨日的失误已无法弥补,但明天的输赢仍可以拼搏。\n——林登·B·约翰逊, 1964", "希望之末,败亡之始。\n——夏尔·戴高乐, 1945", "我挂冠回乡之时,惟余两袖清风。\n——安东尼奥·德·奥利韦拉·萨拉查, 1968", "拆毁纪念像时,得留下底座。它们将来总会派上用处。\n——斯坦尼斯瓦夫·耶日·莱茨, 1957", "不要害怕真理之路上无人同行。\n——罗伯特·F·肯尼迪, 1968", "这火箭什么都好,就是目的地选错了星球。\n——韦恩赫尔·冯·布劳恩在V-2火箭首次打击伦敦后, 1944", "不要祈祷更安逸的生活,我的朋友,祈祷自己成为更坚强的人。\n——约翰·F·肯尼迪, 1963", "乐观主义者认为这个世界是所有可能中最好的,而悲观主义者担心这就是真的。\n——詹姆斯·布朗奇·卡贝尔, 《银马》, 1926", "当魔鬼和你勾肩搭背时,你很难认出他来。\n——阿尔伯特·施佩尔, 1972", "他们对你的要求不多: 只是要你去恨你所爱的,去爱你所厌的。\n——鲍里斯·帕斯捷尔纳克, 1960", "大部分经济学上的谬误都源自于\"定量馅饼\"的前提假设,以为一方得益,另一方就必有所失。\n——米尔顿·弗里德曼, 1980", "世界上有三种谎言: 谎言,糟糕透顶的谎言和统计数据。\n——马克·吐温, 1907", "咬我一次,可耻在狗;咬我多次,纵容它的我才可耻。\n——菲莉丝·施拉夫利, 1995", "风水这个东西,你要信也可以,但是我更相信事在人为。\n——李嘉诚, 1969", "建立个人和企业的良好信誉,这是资产负债表之中见不到,但却是价值无限的资产。\n——李嘉诚, 1967", "财富聚散无常,唯学问终生受用。\n——何鸿燊, 1966", "人们常言道:\"我们生活在一个腐败,虚伪的社会当中。\"这也不尽然。心慈好善的人仍占多数。\n——若望·保禄一世, 1978", "这世界上半数的困惑,都来源于我们不知道自己的需求是多么微不足道。\n——理查德·E·伯德海军上将, 于南极洲, 1935"];
    [ScriptMethod(name: "Shenanigans", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19504"], suppress: SHENANIGAN_DELAY + SHENANIGAN_DURATION, userControl: false)]
    public void Shenanigans(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableShenanigans)
        {
            return;
        }

        bool signalled = ScriptRuntime.Wait(accessory, shenaniganSemaphore, SHENANIGAN_DELAY);
        if (!signalled)
        {
            return;
        }

        string prompt = quotes[new System.Random().Next(0, quotes.Count)];
        ScriptRuntime.Schedule(accessory, SHENANIGAN_DELAY, () =>
        {
            if (!string.IsNullOrWhiteSpace(prompt))
            {
                if (enablePrompts)
                {
                    accessory.TextInfo(prompt, SHENANIGAN_DURATION);
                }

                accessory.tts(prompt);
            }
        });
    }

    [ScriptMethod(name: "通用 小队排序测试", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo"])]
    public void 通用_小队排序测试(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        string processedText = (@event["Message"]).Trim().ToLower();
        if (!string.Equals(processedText, "kdmutest"))
        {
            return;
        }

        string text = "请确认如下小队排序是否正确:\n";
        string log = string.Empty;
        KodakkuAssist.Data.IGameObject? sourceObject = null;
        string[] roles = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];
        KodakkuAssist.Module.GameOperate.MarkType[] marks = [MarkType.Stop1, // MT
 MarkType.Stop2, // OT (ST)
 MarkType.Bind1, // H1
 MarkType.Bind2, // H2
 MarkType.Attack1, // M1 (D1)
 MarkType.Attack2, // M2 (D2)
 MarkType.Attack3, // R1 (D3)
 MarkType.Attack4]; // R2 (D4)
        for (int i = 0; i < marks.Length; ++i)
        {
            accessory.Method.Mark(accessory.Data.PartyList[i], marks[i]);
            sourceObject = accessory.Data.Objects.SearchById(accessory.Data.PartyList[i]);
            if (sourceObject == null || !sourceObject.IsValid())
            {
                continue;
            }
            else
            {
                if (sourceObject is not ICharacter sourceICharacter)
                {
                    continue;
                }
                else
                {
                    text += $"{roles[i]}:{sourceICharacter.Name}，标记{marks[i].ToString()}。";
                    if (i < marks.Length - 1)
                    {
                        text += "\n";
                    }

                    log += $"Mark {accessory.Data.PartyList[i]} as {marks[i].ToString()}\n";
                }
            }
        }

        switch (partyTestChannel)
        {
            case PartyTestChannels.不发送到任何频道:
            {
                break;
            }

            case PartyTestChannels.默语频道_仅自己可见:
            {
                accessory.Method.SendChat($"/e \n{text}");
                break;
            }

            case PartyTestChannels.小队频道_所有队员可见:
            {
                accessory.Method.SendChat($"/p \n{text}");
                break;
            }

            default:
            {
                break;
            }
        }

        if (enablePrompts)
        {
            accessory.TextInfo(text, PARTY_TEST_DURATION);
        }

        accessory.tts(text);
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"\n----- Party Test Text -----\n{text}\n\n----- Party Test Log -----\n{log}");
        }
    }

    [ScriptMethod(name: "通用 小队排序测试清除", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo"], userControl: false)]
    public void 通用_小队排序测试清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        string processedText = (@event["Message"]).Trim().ToLower();
        if (!string.Equals(processedText, "kdmuclear"))
        {
            return;
        }

        accessory.Method.MarkClear();
        if (enableDebugLogging)
        {
            accessory.Log.Debug("Now trying to clear party test signs...");
        }
    }

    [ScriptMethod(name: "通用 呼啦啦爆炎 (数据收集1)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(02A1|02A2|02A3|02A4|02A5|02A6)$"], userControl: false)]
    public void 通用_呼啦啦爆炎_数据收集1(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        var targetObject = accessory.Data.Objects.SearchById(targetId);
        if (targetObject == null || !targetObject.IsValid())
        {
            return;
        }
        else
        {
            if (targetObject.DataId != 19504)
            {
                return;
            }
        }

        string log = $"@event[\"Id\"]={@event["Id"]}, ";
        if (string.Equals(@event["Id"], "02A1"))
        {
            fakeFlagrantFire = true;
            flagrantFireObfuscationSemaphore.Set();
            log += "fake Flagrant Fire";
        }

        if (string.Equals(@event["Id"], "02A2"))
        {
            fakeFlagrantFire = false;
            flagrantFireObfuscationSemaphore.Set();
            log += "real Flagrant Fire";
        }

        if (string.Equals(@event["Id"], "02A3"))
        {
            log += "fake Blizzard Blowout";
        }

        if (string.Equals(@event["Id"], "02A4"))
        {
            log += "real Blizzard Blowout";
        }

        if (string.Equals(@event["Id"], "02A5"))
        {
            log += "fake Thrumming Thunder";
        }

        if (string.Equals(@event["Id"], "02A6"))
        {
            log += "real Thrumming Thunder";
        }

        if (enableDebugLogging)
        {
            accessory.Log.Debug(log);
        }
    }

    [ScriptMethod(name: "通用 呼啦啦爆炎 (数据收集2)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(0080|007F)$"], userControl: false)]
    public void 通用_呼啦啦爆炎_数据收集2(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        lock (partyMembersWithFlagrantFire)
        {
            partyMembersWithFlagrantFire.Add(targetId);
            if (partyMembersWithFlagrantFire.Count == 2)
            {
                if (string.Equals(@event["Id"], "0080"))
                {
                    stackFlagrantFireIcon = true;
                    flagrantFireIconSemaphore.Set();
                    if (enableDebugLogging)
                    {
                        accessory.Log.Debug($"""
                                                 stackFlagrantFireIcon={stackFlagrantFireIcon}
                                                 partyMembersWithFlagrantFire:{string.Join(",", partyMembersWithFlagrantFire)}
                                                 """);
                    }
                }
            }

            if (partyMembersWithFlagrantFire.Count == 1)
            {
                if (string.Equals(@event["Id"], "007F"))
                {
                    stackFlagrantFireIcon = false;
                    flagrantFireIconSemaphore.Set();
                    if (enableDebugLogging)
                    {
                        accessory.Log.Debug($"""
                                                 stackFlagrantFireIcon={stackFlagrantFireIcon}
                                                 partyMembersWithFlagrantFire:{string.Join(",", partyMembersWithFlagrantFire)}
                                                 """);
                    }
                }
            }
        }
    }

    [ScriptMethod(name: "通用 呼啦啦爆炎 (范围)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(0080|007F)$"], suppress: COMMON_INTERVAL)]
    public void 通用_呼啦啦爆炎_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        var currentProperties = DrawTools.Create(accessory);
        bool signalled = ScriptRuntime.Wait(accessory, flagrantFireObfuscationSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        signalled = ScriptRuntime.Wait(accessory, flagrantFireIconSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        if (stackFlagrantFireIcon)
        {
            if (!fakeFlagrantFire)
            {
                foreach (ulong i in partyMembersWithFlagrantFire)
                {
                    currentProperties = DrawTools.Create(accessory, scale: new(6), owner: i, color: colourOfDirectionIndicators.V4.WithW(1), duration: 5875);
                    DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
                }
            }
            else
            {
                for (int i = 0; i < 8; ++i)
                {
                    currentProperties = DrawTools.Create(accessory, scale: new(5), owner: accessory.Data.PartyList[i], color: accessory.Data.DefaultDangerColor, duration: 5875);
                    DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
                }
            }
        }
        else
        {
            if (!fakeFlagrantFire)
            {
                for (int i = 0; i < 8; ++i)
                {
                    currentProperties = DrawTools.Create(accessory, scale: new(5), owner: accessory.Data.PartyList[i], color: accessory.Data.DefaultDangerColor, duration: 5875);
                    DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
                }
            }
            else
            {
                currentProperties = DrawTools.Create(accessory, scale: new(6), owner: accessory.Data.Me, color: colourOfDirectionIndicators.V4.WithW(1), duration: 5875);
                DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
            }
        }
    }

    [ScriptMethod(name: "通用 呼啦啦爆炎 (技能特效屏蔽,引擎方法)", eventType: EventTypeEnum.VfxEvent, eventCondition: ["Id:regex:^(128|127)$"])]
    public void 通用_呼啦啦爆炎_技能特效屏蔽_引擎方法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableAnimationBlockade)
        {
            return;
        }

        if (animationBlockadeMode != AnimationBlockadeModes.引擎方法_根据handle移除指定特效)
        {
            return;
        }

        if (!string.Equals(@event["Type"], "LockOn"))
        {
            return;
        }

        if (!convertHandleIdToDecimal(@event["Handle"], out var handleId))
        {
            return;
        }

        accessory.Method.VfxMethod.RemoveVfx(handleId, VfxType.LockOn);
    }

    [ScriptMethod(name: "通用 呼啦啦爆炎 (数据清除)", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(47778|47779)$"], suppress: COMMON_INTERVAL, userControl: false)]
    public void 通用_呼啦啦爆炎_数据清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        fakeFlagrantFire = false;
        flagrantFireObfuscationSemaphore.Reset();
        partyMembersWithFlagrantFire.Clear();
        stackFlagrantFireIcon = false;
        flagrantFireIconSemaphore.Reset();
    }

    [ScriptMethod(name: "通用 扩大大冰封 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47768|47774)$"])]
    public void 通用_扩大大冰封_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, duration: 5000, color: colourOfExtremelyDangerousAttacks.V4.WithW(1));
        if (!enableAnimationBlockade)
        {
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Fan, currentProperties);
        }
        else
        {
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
        }
    }

    [ScriptMethod(name: "通用 扩大大冰封 (技能特效屏蔽,引擎方法)", eventType: EventTypeEnum.VfxEvent, eventCondition: ["Id:737"])]
    public void 通用_扩大大冰封_技能特效屏蔽_引擎方法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableAnimationBlockade)
        {
            return;
        }

        if (animationBlockadeMode != AnimationBlockadeModes.引擎方法_根据handle移除指定特效)
        {
            return;
        }

        if (!string.Equals(@event["Type"], "Omen"))
        {
            return;
        }

        if (!convertHandleIdToDecimal(@event["Handle"], out var handleId))
        {
            return;
        }

        accessory.Method.VfxMethod.RemoveVfx(handleId, VfxType.Omen);
    }

    [ScriptMethod(name: "通用 扩大大冰封 (技能特效屏蔽,传统方法)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47768|47771)$"])]
    public void 通用_扩大大冰封_技能特效屏蔽_传统方法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableAnimationBlockade)
        {
            return;
        }

        if (animationBlockadeMode != AnimationBlockadeModes.传统方法_改变透明施法者的可见性)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var sourceObject = accessory.Data.Objects.SearchById(sourceId);
        if (sourceObject == null || !sourceObject.IsValid())
        {
            return;
        }
        else
        {
            adjustVisibility(accessory, sourceObject, false, VISIBILITY_RECOVERY_DELAY + 5000);
        }
    }

    [ScriptMethod(name: "通用 劈啪啪暴雷 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47775|47777)$"])]
    public void 通用_劈啪啪暴雷_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(10, 40), owner: sourceId, duration: 5000, color: colourOfExtremelyDangerousAttacks.V4.WithW(1));
        if (!enableAnimationBlockade)
        {
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Rect, currentProperties);
        }
        else
        {
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
        }
    }

    [ScriptMethod(name: "通用 劈啪啪暴雷 (技能特效屏蔽,引擎方法)", eventType: EventTypeEnum.VfxEvent, eventCondition: ["Id:171"])]
    public void 通用_劈啪啪暴雷_技能特效屏蔽_引擎方法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableAnimationBlockade)
        {
            return;
        }

        if (animationBlockadeMode != AnimationBlockadeModes.引擎方法_根据handle移除指定特效)
        {
            return;
        }

        if (!string.Equals(@event["Type"], "Omen"))
        {
            return;
        }

        if (!convertHandleIdToDecimal(@event["Handle"], out var handleId))
        {
            return;
        }

        accessory.Method.VfxMethod.RemoveVfx(handleId, VfxType.Omen);
    }

    [ScriptMethod(name: "通用 劈啪啪暴雷 (技能特效屏蔽,传统方法)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47775|47776)$"])]
    public void 通用_劈啪啪暴雷_技能特效屏蔽_传统方法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!enableAnimationBlockade)
        {
            return;
        }

        if (animationBlockadeMode != AnimationBlockadeModes.传统方法_改变透明施法者的可见性)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var sourceObject = accessory.Data.Objects.SearchById(sourceId);
        if (sourceObject == null || !sourceObject.IsValid())
        {
            return;
        }
        else
        {
            adjustVisibility(accessory, sourceObject, false, VISIBILITY_RECOVERY_DELAY + 5000);
        }
    }

    [ScriptMethod(name: "P1 恶狠狠毁荡 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50179"])]
    public void P1_恶狠狠毁荡_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(100), radian: float.Pi / 3 * 2, owner: sourceId, targetObject: targetId, color: colourOfExtremelyDangerousAttacks.V4.WithW(1), duration: 5000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
        currentProperties = DrawTools.Create(accessory, scale: new(100), radian: float.Pi / 3 * 2, owner: sourceId);
        currentProperties.TargetResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
        currentProperties.TargetOrderIndex = 2;
        currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
        currentProperties.Delay = 5000;
        currentProperties.DestoryAt = 3375;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
    }

    [ScriptMethod(name: "P1 超驱动 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50722"])]
    public void P1_超驱动_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
        currentProperties.Delay = 5000;
        currentProperties.DestoryAt = 7375;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P1 连环环陷阱 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5078"])]
    public void P1_连环环陷阱_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = ((int)(doubleTroubleTrapDuration * 1000));
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P1_连环环陷阱_范围_{targetId}", scale: new(6), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P1 连环环陷阱 (击退指示)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5078"])]
    public void P1_连环环陷阱_击退指示(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        if (targetId == accessory.Data.Me)
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = ((int)(doubleTroubleTrapDuration * 1000));
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P1_连环环陷阱_击退指示_{targetId}", scale: new(2, 14), owner: accessory.Data.Me, targetObject: targetId, rotation: float.Pi, color: colourOfDirectionIndicators.V4.WithW(1));
        currentProperties.FadeDistance = 6;
        currentProperties.FadeCentreObject = targetId;
        currentProperties.Delay = delay;
        currentProperties.DestoryAt = duration;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
    }

    [ScriptMethod(name: "P1 连环环陷阱 (范围与击退指示清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5078"], userControl: false)]
    public void P1_连环环陷阱_范围与击退指示清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P1_连环环陷阱_范围_{targetId}");
        accessory.Method.RemoveDraw($"P1_连环环陷阱_击退指示_{targetId}");
    }

    [ScriptMethod(name: "P1 众神之像 (阶段控制)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:48370"], userControl: false)]
    public void P1_众神之像_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        Interlocked.Increment(ref phase);
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P1 众神之像1 波动弹 (击退指示)", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"])]
    public void P1_众神之像1_波动弹_击退指示(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        if (targetId != accessory.Data.Me)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(2, 13), owner: targetId);
        currentProperties.FixRotation = true;
        currentProperties.Rotation = 0;
        currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
        currentProperties.DestoryAt = 5125;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
    }

    [ScriptMethod(name: "P1 众神之像1 玄乎乎魔法 (数据收集)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47764"], userControl: false)]
    public void P1_众神之像1_玄乎乎魔法_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        Interlocked.Increment(ref phase1sub2_mysteryMagicCounter);
        if (phase1sub2_mysteryMagicCounter == 1)
        {
            phase1sub2_waveCannonSemaphore.Set();
        }
    }

    [ScriptMethod(name: "P1 众神之像1 波动炮 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47764"])]
    public void P1_众神之像1_波动炮_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        bool signalled = ScriptRuntime.Wait(accessory, phase1sub2_waveCannonSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        for (int i = 0; i < 8; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6, 100), position: new Vector3(100, 0, 65), targetObject: accessory.Data.PartyList[i], color: accessory.Data.DefaultDangerColor, delay: 5625, duration: 4375);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
        }
    }

    [ScriptMethod(name: "P1 众神之像1 爆炸 (精确范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47786"])]
    public void P1_众神之像1_爆炸_精确范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        Vector3 effectPosition = ARENA_CENTER;
        try
        {
            effectPosition = JsonConvert.DeserializeObject<Vector3>(@event["EffectPosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("EffectPosition deserialization failed.");
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(4), position: effectPosition, color: colourOfDirectionIndicators.V4.WithW(1), duration: 3000);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P1 众神之像2 重力弹 (范围)", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"])]
    public void P1_众神之像2_重力弹_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        if (Vector3.Distance(sourcePosition, new Vector3(102.5f, 22.5f, 27)) > COMMON_DEVIATION)
        {
            return;
        }

        int delay = -1;
        int duration = -1;
        if (phase1sub3_isFirstHalf)
        {
            delay = 0;
            duration = 6500;
        }
        else
        {
            delay = 3875;
            duration = 4625;
        }

        if (delay < 0 || duration < 0)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(5), owner: targetId, color: colourOfDirectionIndicators.V4.WithW(1), delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P1 众神之像2 岩石弹 (范围)", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"])]
    public void P1_众神之像2_岩石弹_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        if (Vector3.Distance(sourcePosition, new Vector3(126, 7, 41.5f)) > COMMON_DEVIATION)
        {
            return;
        }

        int delay = -1;
        if (phase1sub3_isFirstHalf)
        {
            delay = 6500;
        }
        else
        {
            delay = 8500;
        }

        if (delay < 0)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(5), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: 4000);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P1 众神之像2 恶狠狠毁荡 (阶段控制)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50179"], userControl: false)]
    public void P1_众神之像2_恶狠狠毁荡_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        phase1sub3_isFirstHalf = false;
    }

    [ScriptMethod(name: "P1 众神之像2 重力波与扑杀的神气 (范围)", eventType: EventTypeEnum.ObjectEffect, eventCondition: ["Id1:64"])]
    public void P1_众神之像2_重力波与扑杀的神气_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["Id2"], "128"))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        Vector3 orientation = ARENA_CENTER;
        if (Vector3.Distance(sourcePosition, new Vector3(92, 15, 27)) < COMMON_DEVIATION)
        {
            orientation = new Vector3(ARENA_CENTER.X - 10, ARENA_CENTER.Y, ARENA_CENTER.Z);
        }

        if (Vector3.Distance(sourcePosition, new Vector3(116, 6.5f, 43)) < COMMON_DEVIATION)
        {
            orientation = new Vector3(ARENA_CENTER.X + 10, ARENA_CENTER.Y, ARENA_CENTER.Z);
        }

        if (Vector3.Distance(orientation, ARENA_CENTER) < COMMON_DEVIATION)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(100), radian: float.Pi, position: ARENA_CENTER, targetPosition: orientation, color: accessory.Data.DefaultDangerColor, duration: 5000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
    }

    [ScriptMethod(name: "P1 众神之像3 睡魔的神气 (范围)", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"])]
    public void P1_众神之像3_睡魔的神气_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        if (Vector3.Distance(sourcePosition, new Vector3(107, 8.5f, 43)) < COMMON_DEVIATION)
        {
            var currentProperties = DrawTools.Create(accessory, scale: new(5), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: 3000, duration: 6000);
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
        }
    }

    [ScriptMethod(name: "P1 众神之像3 懒惰的神气与圣母颂 (面向指示)", eventType: EventTypeEnum.ObjectEffect, eventCondition: ["Id1:64"])]
    public void P1_众神之像3_懒惰的神气与圣母颂_面向指示(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 1 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["Id2"], "128"))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        float rotation = -(float.Pi * 2);
        if (Vector3.Distance(sourcePosition, new Vector3(105.25f, 13.5f, 34)) < COMMON_DEVIATION)
        {
            rotation = float.Pi * 2;
        }

        if (Vector3.Distance(sourcePosition, new Vector3(95, 12.5f, 25)) < COMMON_DEVIATION)
        {
            rotation = float.Pi;
        }

        if (rotation < 0)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(1, 3), owner: accessory.Data.Me);
        currentProperties.FixRotation = true;
        currentProperties.Rotation = rotation;
        currentProperties.Color = accessory.Data.DefaultSafeColor;
        currentProperties.DestoryAt = 9875;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
    }

#region P1 指路
    internal static bool P1Guide_DebugEnabled;

    public enum P1Guide_BigIceSealGuideMode
    {
        斜角黑泥,
        _1A四人分摊_TH上半场,
        _1A四人分摊_MT组上半场,
        _1A四人分摊_T远北奶近南,
        Yan式八人全分摊,
    }

    public enum P1Guide_BigIceSealMtUpperHalfTankMode
    {
        不交换分组_MT上半场,
        交换分组_ST上半场,
    }

    public enum P1Guide_Statue3ArrowGuideMode
    {
        _1A,
        _1A改,
        方逆,
        方顺,
    }

    public enum P1Guide_Statue3TetherGuideMode
    {
        魅惑在外,
        魅惑在内,
        全固定,
    }

    private enum P1Guide_Statue3TetherType
    {
        Unknown,
        睡眠,
        魅惑,
    }

    public enum P1Guide_XuanHuHuGuideMode
    {
        固定半场,
        盗火烬,
    }






    // P1 子阶段：
    // 1.0 = P1 开场/未记录神像
    // 1.1 = P1 神像1
    // 1.2 = P1 神像2
    // 1.3 = P1 神像3
    // 2.0 = P2
    // 3.0 = P3
    private double P1Guide__phase = 1.0;
    private int P1Guide__p1StatueCount = 0;
    private void P1Guide_Init(ScriptAccessory sa)
    {
        P1Guide__phase = 1.0;
        P1Guide__p1StatueCount = 0;
        lock (P1Guide__iceFireLock)
        {
            P1Guide__iceIsReal = null;
            P1Guide__iceDiagonalIsLeftUpRightDown = null;
            P1Guide__actualStack = null;
            P1Guide__xmlFireIsReal = null;
            P1Guide__xmlRawSpread = null;
            P1Guide__xmlIceMainDiagonal = null;
            P1Guide__xmlIceFireReady.Reset();
            P1Guide__iceFireTargets.Clear();
            P1Guide__waveCannonTargets.Clear();
            P1Guide__action47784Targets.Clear();
            P1Guide__action47784GuideSent = false;
            P1Guide__action47784Started = false;
        }

        lock (P1Guide__bigIceSealLock)
        {
            P1Guide__bigIceSealSafeIsLeftUpRightDown = null;
            P1Guide__lastBigIceSealGuidePos = null;
            P1Guide__bigIceSealTetherTargets.Clear();
            P1Guide__bigIceSealActive = false;
            P1Guide__bigIceSealGuideStarted = false;
            P1Guide__bigIceSealSecondGuideDone = false;
            P1Guide__bigIceSealTetherDetectionEnabled = false;
            P1Guide__bigIceSealTetherDetectionWindowStarted = false;
        }

        P1Guide_ResetStatue3ArrowState();
    }

    [ScriptMethod(name: "P1指路 · Set Phase 1", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo", "Message:KASP1"], userControl: false)]
    public void P1Guide_SetP1(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P1Guide__phase = 1.1;
        P1Guide__p1StatueCount = 1;
        P1Guide_ResetStatue3ArrowState();
    }

    [ScriptMethod(name: "P1指路 · Set Phase 2", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo", "Message:KASP2"], userControl: false)]
    public void P1Guide_SetP2(Event evt, ScriptAccessory sa) => P1Guide__phase = 2.0;
    [ScriptMethod(name: "P1指路 · Set Phase 3", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo", "Message:KASP3"], userControl: false)]
    public void P1Guide_SetP3(Event evt, ScriptAccessory sa) => P1Guide__phase = 3.0;
    [ScriptMethod(name: "P1指路 · Show Phase", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo", "Message:phase"], userControl: false)]
    public void P1Guide_ShowPhase(Event evt, ScriptAccessory sa) => sa.Debug($"当前 Phase={P1Guide__phase}, P1StatueCount={P1Guide__p1StatueCount}");
    [ScriptMethod(name: "P1指路 · P1_众神之像_阶段控制", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:48370"], userControl: false)]
    public void P1Guide_P1_众神之像_阶段控制(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P1Guide__phase >= 2.0)
            return;
        P1Guide__p1StatueCount++;
        P1Guide__phase = P1Guide__p1StatueCount switch
        {
            1 => 1.1,
            2 => 1.2,
            3 => 1.3,
            _ => P1Guide__phase,
        };
        if (P1Guide_IsPhase(P1Guide__phase, 1.3))
            P1Guide_ResetStatue3ArrowState();
        sa.Debug($"P1众神之像阶段控制：Count={P1Guide__p1StatueCount}, Phase={P1Guide__phase}");
    }

    [ScriptMethod(name: "P1指路 · P1结束_切换到P2", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47804"], userControl: false)]
    public void P1Guide_P1结束_切换到P2(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.3))
            return;
        P1Guide__phase = 2.0;
        sa.Debug($"P1结束检测到 47804，切换到 P2。Phase={P1Guide__phase}");
    }

    private readonly object P1Guide__iceFireLock = new();
    // true = 真冰，false = 假冰
    private bool? P1Guide__iceIsReal = null;
    // true = 左上右下，false = 左下右上
    private bool? P1Guide__iceDiagonalIsLeftUpRightDown = null;
    // Coda原始头标分类，仅供原逻辑记录/调试；最终散摊需结合火真假。
    private bool? P1Guide__actualStack = null;
    private bool? P1Guide__xmlFireIsReal;
    private bool? P1Guide__xmlRawSpread;
    private bool? P1Guide__xmlIceMainDiagonal;
    private readonly ManualResetEvent P1Guide__xmlIceFireReady = new(false);
    private readonly HashSet<uint> P1Guide__iceFireTargets = new();
    private readonly HashSet<uint> P1Guide__waveCannonTargets = new();
    private readonly Dictionary<uint, Vector3> P1Guide__action47784Targets = new();
    private bool P1Guide__action47784GuideSent = false;
    private bool P1Guide__action47784Started = false;
    private static readonly Vector3 P1Guide_UpperLeftPoint = new(93.90f, 0.00f, 93.94f);
    private static readonly Vector3 P1Guide_UpperRightPoint = new(106.09f, 0.00f, 93.93f);
    private static readonly Vector3 P1Guide_UpperLeftAreaUpperPoint = new(94.67f, 0.00f, 88.49f);
    private static readonly Vector3 P1Guide_UpperRightAreaUpperPoint = new(108.29f, 0.00f, 88.06f);
    private static readonly Vector3 P1Guide_LowerLeftPoint = new(93.90f, 0.00f, 106.06f);
    private static readonly Vector3 P1Guide_LowerRightPoint = new(106.09f, 0.00f, 106.07f);
    private const uint P1Guide_RealIceAction = 47768;
    private const uint P1Guide_StackIcon = 0x0080;
    private const uint P1Guide_SpreadIcon = 0x007F;
    // p1完整.xml：按用户要求只用于固定半场的分散指路，分组固定选择XML的TH/DPS分支。
    [ScriptMethod(name: "P1指路 · 固定半场XML冰方向", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47768|47774)$"], userControl: false)]
    public void P1Guide_RecordXmlSpreadIce(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1) || P1Guide_XuanHuHuMode != P1Guide_XuanHuHuGuideMode.固定半场)
            return;
        lock (P1Guide__iceFireLock)
        {
            if (!ScriptRuntime.IsCurrent(sa))
                return;
            // RadToDir(h,-4)：四斜向NW/SW/SE/NE；保留原始方向，不按真假冰反转。
            var direction = (ev.SourceRotation / Math.PI + 1.0) * 2.0 - 0.5;
            direction = ((direction + 0.5) % 4.0 + 4.0) % 4.0 - 0.5;
            P1Guide__xmlIceMainDiagonal = (int)Math.Round(direction) % 2 == 0;
            P1Guide_SetXmlIceFireReady();
        }
    }

    [ScriptMethod(name: "P1指路 · 固定半场XML火真假与散摊", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(02A1|02A2|007F|0080)$"], userControl: false)]
    public void P1Guide_RecordXmlSpreadFire(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1) || P1Guide_XuanHuHuMode != P1Guide_XuanHuHuGuideMode.固定半场)
            return;
        var icon = ev["Id"];
        var isFireTruth = icon is "02A1" or "02A2";
        if (isFireTruth)
        {
            var boss = sa.Data.Objects.SearchById(ev.TargetId);
            if (boss == null || !boss.IsValid() || boss.DataId != 19504)
                return;
        }
        else if (!sa.Data.PartyList.Any(id => (ulong)id == ev.TargetId))
            return;
        lock (P1Guide__iceFireLock)
        {
            if (!ScriptRuntime.IsCurrent(sa))
                return;
            if (isFireTruth)
                P1Guide__xmlFireIsReal = icon == "02A2";
            else
                P1Guide__xmlRawSpread = icon == "007F";
            P1Guide_SetXmlIceFireReady();
        }
    }

    // 调用方持有iceFireLock；false也是已采集，不把假火/原始分摊误判为“未准备”。
    private void P1Guide_SetXmlIceFireReady()
    {
        // 实际分摊仍走原Coda点位，不额外要求XML的47768/47774方向；实际分散才等XML方向。
        if (P1Guide__xmlFireIsReal.HasValue && P1Guide__xmlRawSpread.HasValue &&
            (P1Guide__xmlFireIsReal.Value != P1Guide__xmlRawSpread.Value || P1Guide__xmlIceMainDiagonal.HasValue))
            P1Guide__xmlIceFireReady.Set();
    }

    private static Vector3 P1Guide_GetXmlThDpsSpreadPoint(int partyIndex, bool iceMainDiagonal)
    {
        if (partyIndex < 0 || partyIndex >= 8)
            throw new ArgumentOutOfRangeException(nameof(partyIndex));
        // XML myIdx=partyIndex+1：MT/D1、ST/D2、H1/D3、H2/D4分别取1、2、3、4点。
        var dir4 = partyIndex < 4 ? (iceMainDiagonal ? 1 : 0) : (iceMainDiagonal ? 3 : 2);
        var local = (partyIndex % 4) switch
        {
            0 => new Vector2(-1f, -6.5f),
            1 => new Vector2(-6.5f, -1f),
            2 => dir4 % 2 == 0 ? new Vector2(-9f, -9f) : new Vector2(-1f, -14f),
            _ => dir4 % 2 == 0 ? new Vector2(-14f, -1f) : new Vector2(-9f, -9f),
        };
        // PictoACT Dir4是四正向旋转：0不转、1逆时针90°、2为180°、3为逆时针270°。
        var offset = dir4 switch
        {
            0 => local,
            1 => new Vector2(local.Y, -local.X),
            2 => -local,
            _ => new Vector2(-local.Y, local.X),
        };
        return new Vector3(100f + offset.X, 0.1f, 100f + offset.Y);
    }

    [ScriptMethod(name: "P1指路 · P1_冰爆_记录冰真假与方向", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47768|47771)$"], userControl: false)]
    public void P1Guide_P1_冰爆_记录冰真假与方向(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1))
            return;
        var actionId = evt.ActionId();
        bool iceIsReal = actionId == P1Guide_RealIceAction;
        bool rawDiagonalIsLeftUpRightDown = P1Guide_IsLeftUpRightDownByRotation(evt.SourceRotation());
        // 47768 真冰：实际覆盖方向 = SourceRotation 判断出来的方向
        // 47771 假冰：实际覆盖方向 = 反方向
        bool actualDiagonalIsLeftUpRightDown = iceIsReal ? rawDiagonalIsLeftUpRightDown : !rawDiagonalIsLeftUpRightDown;
        lock (P1Guide__iceFireLock)
        {
            P1Guide__iceIsReal = iceIsReal;
            P1Guide__iceDiagonalIsLeftUpRightDown = actualDiagonalIsLeftUpRightDown;
        }

        sa.Debug($"""
        Ice cast:
        Phase={P1Guide__phase}
        ActionId={actionId}
        SourceRotation={evt.SourceRotation()}
        IceIsReal={iceIsReal}
        RawDiagonal={(rawDiagonalIsLeftUpRightDown ? "左上右下" : "左下右上")}
        ActualDiagonal={(actualDiagonalIsLeftUpRightDown ? "左上右下" : "左下右上")}
        UpperCoveredPoint={(actualDiagonalIsLeftUpRightDown ? "左上点" : "右上点")}
        """);
    }

    [ScriptMethod(name: "P1指路 · P1_冰爆_记录分摊散开", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(0080|007F)$"], userControl: false)]
    public void P1Guide_P1_冰爆_记录分摊散开(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1))
            return;
        uint iconId = evt.IconId();
        uint targetId = evt.TargetId();
        if (targetId == 0)
            return;
        lock (P1Guide__iceFireLock)
        {
            P1Guide__iceFireTargets.Add(targetId);
            // 2 个 0080：认为实际是分摊
            if (P1Guide__iceFireTargets.Count == 2 && iconId == P1Guide_StackIcon)
                P1Guide__actualStack = true;
            // 8 个 007F：认为实际是散开
            if (P1Guide__iceFireTargets.Count == 8 && iconId == P1Guide_SpreadIcon)
                P1Guide__actualStack = false;
        }
    // sa.Debug($"""
    // Fire icon:
    // Phase={_phase}
    // IconId=0x{iconId:X4}
    // TargetId=0x{targetId:X}
    // TargetCount={_iceFireTargets.Count}
    // ActualStack={_actualStack}
    // """);
    }

    [ScriptMethod(name: "P1指路 · P1_冰爆_记录002D点名", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"], userControl: false)]
    public void P1Guide_P1_冰爆_记录002D点名(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        uint targetId = evt.TargetId();
        uint sourceId = evt.SourceId();
        uint tetherPlayerId = sa.Data.PartyList.Contains(targetId) ? targetId : sa.Data.PartyList.Contains(sourceId) ? sourceId : targetId;
        if (tetherPlayerId == 0)
            return;
        // 神像1：只记录玄乎乎魔法需要的 002D。
        if (P1Guide_IsPhase(P1Guide__phase, 1.1))
        {
            lock (P1Guide__iceFireLock)
            {
                P1Guide__waveCannonTargets.Add(tetherPlayerId);
            }

            sa.Debug($"神像1 002D记录：Player=0x{tetherPlayerId:X}, Source=0x{sourceId:X}, Target=0x{targetId:X}, IsMe={tetherPlayerId == sa.Data.Me}, Phase={P1Guide__phase}");
            return;
        }

        // 神像2：只在扩大大冰封结算后 5 秒检测窗打开时，才接受 002D 并触发第二段。
        if (P1Guide_IsPhase(P1Guide__phase, 1.2))
        {
            bool shouldSendBigIceSealSecondGuide = false;
            bool bigIceSealDetectionEnabledSnapshot = false;
            P1Guide_BigIceSealGuideMode modeSnapshot = P1Guide_BigIceSealMode;
            double phaseSnapshot = P1Guide__phase;
            Vector3? firstGuidePosSnapshot = null;
            lock (P1Guide__bigIceSealLock)
            {
                bigIceSealDetectionEnabledSnapshot = P1Guide__bigIceSealTetherDetectionEnabled;
                if (P1Guide__bigIceSealActive && P1Guide__bigIceSealTetherDetectionEnabled && !P1Guide__bigIceSealSecondGuideDone)
                {
                    P1Guide__bigIceSealTetherTargets.Add(tetherPlayerId);
                    if (tetherPlayerId == sa.Data.Me)
                    {
                        modeSnapshot = P1Guide_BigIceSealMode;
                        phaseSnapshot = P1Guide__phase;
                        firstGuidePosSnapshot = P1Guide__lastBigIceSealGuidePos;
                        P1Guide__bigIceSealSecondGuideDone = true;
                        P1Guide__bigIceSealActive = false;
                        P1Guide__bigIceSealTetherDetectionEnabled = false;
                        shouldSendBigIceSealSecondGuide = true;
                    }
                }
            }

            sa.Debug($"神像2 002D：Player=0x{tetherPlayerId:X}, Source=0x{sourceId:X}, Target=0x{targetId:X}, IsMe={tetherPlayerId == sa.Data.Me}, DetectionEnabled={bigIceSealDetectionEnabledSnapshot}, Phase={P1Guide__phase}");
            if (shouldSendBigIceSealSecondGuide)
                P1Guide_SendBigIceSeal002DSecondGuide(sa, modeSnapshot, phaseSnapshot, firstGuidePosSnapshot);
            return;
        }

        // 神像3 002D 由 P1_神像3_002D指路 单独处理。
        sa.Debug($"002D忽略：当前 Phase={P1Guide__phase}, Player=0x{tetherPlayerId:X}, Source=0x{sourceId:X}, Target=0x{targetId:X}");
    }

    [ScriptMethod(name: "P1指路 · P1_冰爆_玄乎乎魔法指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47764"])]
    public void P1Guide_P1_冰爆_玄乎乎魔法指路(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1))
            return;
        ScriptRuntime.Run(sa, async () =>
        {
            await ScriptRuntime.Delay(sa, 100);
            var fixedHalf = P1Guide_XuanHuHuMode == P1Guide_XuanHuHuGuideMode.固定半场;
            if (fixedHalf && !ScriptRuntime.Wait(sa, P1Guide__xmlIceFireReady, 2500))
            {
                sa.Debug("固定半场分散判断缺少XML冰方向/火真假/玩家头标，停止本次指路，避免猜测散摊。");
                return;
            }
            if (!P1Guide_IsPhase(P1Guide__phase, 1.1))
                return;
            bool? iceDiagonalIsLeftUpRightDown;
            bool? iceIsReal;
            bool? actualStack;
            bool xmlSpread;
            bool xmlIceMainDiagonal;
            HashSet<uint> waveCannonTargetsSnapshot;
            lock (P1Guide__iceFireLock)
            {
                iceDiagonalIsLeftUpRightDown = P1Guide__iceDiagonalIsLeftUpRightDown;
                iceIsReal = P1Guide__iceIsReal;
                actualStack = P1Guide__actualStack;
                // XML b散=(b真火==b散raw)：假火必须翻转原始头标。
                xmlSpread = fixedHalf && P1Guide__xmlFireIsReal.HasValue && P1Guide__xmlRawSpread.HasValue &&
                    P1Guide__xmlFireIsReal.Value == P1Guide__xmlRawSpread.Value;
                xmlIceMainDiagonal = P1Guide__xmlIceMainDiagonal.GetValueOrDefault();
                waveCannonTargetsSnapshot = new HashSet<uint>(P1Guide__waveCannonTargets);
            }

            if (iceDiagonalIsLeftUpRightDown == null && !xmlSpread)
            {
                sa.Debug("玄乎乎魔法指路失败：没有记录到冰方向。");
                return;
            }

            var party = sa.Data.PartyList;
            int myIdx = sa.GetMyIndex();
            if (myIdx < 0 || myIdx > 7)
            {
                sa.Debug($"玄乎乎魔法指路失败：自己的 index 异常。MyIndex={myIdx}");
                return;
            }

            bool meHas002D = waveCannonTargetsSnapshot.Contains(sa.Data.Me);
            Vector3 coveredUpperPoint = iceDiagonalIsLeftUpRightDown.GetValueOrDefault() ? P1Guide_UpperLeftPoint : P1Guide_UpperRightPoint;
            Vector3 uncoveredUpperPoint = iceDiagonalIsLeftUpRightDown.GetValueOrDefault() ? P1Guide_UpperRightPoint : P1Guide_UpperLeftPoint;
            Vector3 GetFirstGuidePos(uint playerId)
            {
                bool has002D = waveCannonTargetsSnapshot.Contains(playerId);
                int playerIdx = P1Guide_PartyIndex(party, playerId);
                if (xmlSpread)
                    return P1Guide_GetXmlThDpsSpreadPoint(playerIdx, xmlIceMainDiagonal);
                if (P1Guide_XuanHuHuMode == P1Guide_XuanHuHuGuideMode.固定半场)
                {
                    // 固定半场：0/1/2/3 固定左半场，4/5/6/7 固定右半场。
                    bool isLeftHalf = playerIdx <= 3;
                    bool upperLeftHasIce = iceDiagonalIsLeftUpRightDown.Value;
                    return P1Guide_GetFixedHalfPos(isLeftHalf, has002D, upperLeftHasIce);
                }

                // 盗火烬：002D 去上半场有冰点，其他人去上半场无冰点。
                return has002D ? coveredUpperPoint : uncoveredUpperPoint;
            }

            bool IsRightHalfForSecondGuide(uint playerId)
            {
                int playerIdx = P1Guide_PartyIndex(party, playerId);
                if (P1Guide_XuanHuHuMode == P1Guide_XuanHuHuGuideMode.固定半场)
                {
                    // 固定半场只有第一段半场判定不同；第二段仍按对应半场分左右点。
                    return playerIdx >= 4;
                }

                // 盗火烬按第一段实际去到的点决定左右半场。
                return GetFirstGuidePos(playerId).X > 100.0f;
            }

            Vector3 myFirstGuidePos = GetFirstGuidePos(sa.Data.Me);
            // 分散与分摊共用同一生命周期：第一段3秒到期，5秒后进入预站位。
            var firstGuideDp = sa.WaypointDp(myFirstGuidePos, 3000u, 0, $"P1_冰爆_玄乎乎魔法指路_第一段_{P1Guide_XuanHuHuMode}_{myIdx}");
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, firstGuideDp);
            sa.Debug($"""
            玄乎乎魔法第一段指路:
            Phase={P1Guide__phase}
            Mode={P1Guide_XuanHuHuMode}
            IceIsReal={iceIsReal}
            ActualStack={actualStack}
            XmlSpread={xmlSpread}
            XmlIceMainDiagonal={xmlIceMainDiagonal}
            ActualDiagonal={(iceDiagonalIsLeftUpRightDown.GetValueOrDefault() ? "左上右下" : "左下右上")}
            MyIndex={myIdx}
            MeHas002D={meHas002D}
            FirstSide={(IsRightHalfForSecondGuide(sa.Data.Me) ? "右半场" : "左半场")}
            TargetPoint={myFirstGuidePos}
            DrawName=P1_冰爆_玄乎乎魔法指路_第一段_{P1Guide_XuanHuHuMode}_{myIdx}
            """);
            await ScriptRuntime.Delay(sa, 5000);
            DrawSecondGuide();

            void DrawSecondGuide()
            {
                var rightSidePoints = new List<Vector3>
                {
                    new(102.25f, 0.00f, 100.00f),
                    new(106.81f, 0.00f, 100.00f),
                    new(111.45f, 0.00f, 100.00f),
                    new(116.25f, 0.00f, 100.00f),
                };
                var leftSidePoints = new List<Vector3>
                {
                    new(97.75f, 0.00f, 100.00f),
                    new(93.19f, 0.00f, 100.00f),
                    new(88.55f, 0.00f, 100.00f),
                    new(83.75f, 0.00f, 100.00f),
                };
                var rightSideMembers = party.Where(IsRightHalfForSecondGuide).OrderBy(id => P1Guide_PartyIndex(party, id)).ToList();
                var leftSideMembers = party.Where(id => !IsRightHalfForSecondGuide(id)).OrderBy(id => P1Guide_PartyIndex(party, id)).ToList();
                Vector3? mySecondGuidePos = null;
                int myRightOrder = rightSideMembers.IndexOf(sa.Data.Me);
                if (myRightOrder >= 0 && myRightOrder < rightSidePoints.Count)
                    mySecondGuidePos = rightSidePoints[myRightOrder];
                int myLeftOrder = leftSideMembers.IndexOf(sa.Data.Me);
                if (myLeftOrder >= 0 && myLeftOrder < leftSidePoints.Count)
                    mySecondGuidePos = leftSidePoints[myLeftOrder];
                if (mySecondGuidePos == null)
                {
                    sa.Debug("玄乎乎魔法第二段指路失败：没有找到自己的左右半场排序。");
                    return;
                }

                var secondGuideDp = sa.WaypointDp(mySecondGuidePos.Value, 5000, 0, $"P1_冰爆_玄乎乎魔法指路_第二段_{P1Guide_XuanHuHuMode}_{myIdx}");
                DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, secondGuideDp);
                string side = myRightOrder >= 0 ? "右半场" : "左半场";
                int order = myRightOrder >= 0 ? myRightOrder : myLeftOrder;
                sa.Debug($"""
                玄乎乎魔法第二段指路:
                Phase={P1Guide__phase}
                Mode={P1Guide_XuanHuHuMode}
                Side={side}
                Order={order}
                MyIndex={myIdx}
                TargetPoint={mySecondGuidePos.Value}
                DrawName=P1_冰爆_玄乎乎魔法指路_第二段_{P1Guide_XuanHuHuMode}_{myIdx}
                RightMembers={string.Join(",", rightSideMembers.Select(x => P1Guide_PartyIndex(party, x)))}
                LeftMembers={string.Join(",", leftSideMembers.Select(x => P1Guide_PartyIndex(party, x)))}
                """);
            }
        });
    }

    [ScriptMethod(name: "P1指路 · P1_冰爆_47784换位指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47784"], userControl: false)]
    public void P1Guide_P1_冰爆_47784换位指路(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.1))
            return;
        uint targetId = evt.TargetId();
        Vector3 effectPosition = evt.TargetPosition();
        if (targetId == 0)
            return;
        Dictionary<uint, Vector3>? snapshot = null;
        lock (P1Guide__iceFireLock)
        {
            // 47784 已经完成过一次指路，后面的重复 ActionEffect 直接丢掉
            if (P1Guide__action47784GuideSent)
                return;
            P1Guide__action47784Started = true;
            P1Guide__action47784Targets[targetId] = effectPosition;
            sa.Debug($"""
            47784 ActionEffect:
            Phase={P1Guide__phase}
            Started={P1Guide__action47784Started}
            GuideSent={P1Guide__action47784GuideSent}
            TargetId=0x{targetId:X}
            TargetIndex={sa.Data.PartyList.IndexOf(targetId)}
            TargetPosition={effectPosition}
            Count={P1Guide__action47784Targets.Count}
            """);
            if (P1Guide__action47784Targets.Count < 4)
                return;
            P1Guide__phase = 1.2;
            P1Guide__action47784GuideSent = true;
            snapshot = new Dictionary<uint, Vector3>(P1Guide__action47784Targets);
        }

        ScriptRuntime.Run(sa, async () =>
        {
            await ScriptRuntime.Delay(sa, 100);
            var party = sa.Data.PartyList;
            int myIdx = sa.GetMyIndex();
            if (myIdx < 0 || myIdx > 7)
            {
                sa.Debug($"47784换位指路失败：自己的 index 异常。MyIndex={myIdx}");
                return;
            }

            var lowGroup = Enumerable.Range(0, 4).Where(i => i < party.Count).Select(i => party[i]).ToList();
            var highGroup = Enumerable.Range(4, 4).Where(i => i < party.Count).Select(i => party[i]).ToList();
            Vector3? myGuidePos = P1Guide_Get47784GuidePosForGroup(sa.Data.Me, lowGroup, party, snapshot);
            myGuidePos ??= P1Guide_Get47784GuidePosForGroup(sa.Data.Me, highGroup, party, snapshot);
            if (myGuidePos == null)
            {
                sa.Debug($"""
                47784换位指路：自己不需要指路或没有匹配到。
                MyIndex={myIdx}
                MeWasTargeted={snapshot.ContainsKey(sa.Data.Me)}
                Targets={string.Join(",", snapshot.Keys.Select(x => party.IndexOf(x)).OrderBy(x => x))}
                """);
                return;
            }

            var guideDp = sa.WaypointDp(myGuidePos.Value, 4500, 0, $"P1_冰爆_47784换位指路_{myIdx}");
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, guideDp);
            sa.Debug($"""
            47784换位指路:
            Phase={P1Guide__phase}
            MyIndex={myIdx}
            TargetPoint={myGuidePos.Value}
            DrawName=P1_冰爆_47784换位指路_{myIdx}
            All47784Targets={string.Join(",", snapshot.Keys.Select(x => party.IndexOf(x)).OrderBy(x => x))}
            LowGroupTargets={string.Join(",", snapshot.Keys.Where(x => party.IndexOf(x) >= 0 && party.IndexOf(x) <= 3).Select(x => party.IndexOf(x)).OrderBy(x => x))}
            HighGroupTargets={string.Join(",", snapshot.Keys.Where(x => party.IndexOf(x) >= 4 && party.IndexOf(x) <= 7).Select(x => party.IndexOf(x)).OrderBy(x => x))}
            """);
        });
    }

    private readonly object P1Guide__bigIceSealLock = new();
    private static readonly Vector3 P1Guide_ArenaCenter = new(100.00f, 0.00f, 100.00f);
    // true = 左上右下是安全区，false = 左下右上是安全区
    private bool? P1Guide__bigIceSealSafeIsLeftUpRightDown = null;
    private Vector3? P1Guide__lastBigIceSealGuidePos = null;
    private readonly HashSet<uint> P1Guide__bigIceSealTetherTargets = new();
    private bool P1Guide__bigIceSealActive = false;
    private bool P1Guide__bigIceSealGuideStarted = false;
    private bool P1Guide__bigIceSealSecondGuideDone = false;
    // 只有扩大大冰封 ActionEffect 结算后再等 5 秒，才开启神像2第二段 002D 检测。
    private bool P1Guide__bigIceSealTetherDetectionEnabled = false;
    private bool P1Guide__bigIceSealTetherDetectionWindowStarted = false;
    [ScriptMethod(name: "P1指路 · P1_神像2_记录47774安全对角", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47774|47768)$"], userControl: false)]
    public void P1Guide_P1_神像2_记录47774安全对角(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.2))
            return;
        bool hitIsLeftUpRightDown = P1Guide_IsLeftUpRightDownByRotation(evt.SourceRotation());
        bool safeIsLeftUpRightDown = !hitIsLeftUpRightDown;
        lock (P1Guide__bigIceSealLock)
        {
            P1Guide__bigIceSealSafeIsLeftUpRightDown = safeIsLeftUpRightDown;
        }

        sa.Debug($"神像2安全对角: Phase={P1Guide__phase}, ActionId={evt.ActionId()}, Rot={evt.SourceRotation()}, Hit={(hitIsLeftUpRightDown ? "左上右下" : "左下右上")}, Safe={(safeIsLeftUpRightDown ? "左上右下" : "左下右上")}");
    }

    [ScriptMethod(name: "P1指路 · P1_神像2指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47765"])]
    public void P1Guide_P1_第二次扩大大冰封指路(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.2))
            return;
        _ = ScriptRuntime.Run(sa, async () =>
        {
            await ScriptRuntime.Delay(sa, 100);
            if (!P1Guide_IsPhase(P1Guide__phase, 1.2))
                return;
            int myIdx = sa.GetMyIndex();
            if (myIdx < 0 || myIdx > 7)
            {
                sa.Debug($"扩大大冰封指路失败：自己的 index 异常。MyIndex={myIdx}");
                return;
            }

            bool safeIsLeftUpRightDown;
            lock (P1Guide__bigIceSealLock)
            {
                if (P1Guide__bigIceSealGuideStarted)
                {
                    sa.Debug($"扩大大冰封指路跳过：本次 init 后已经触发过。Mode={P1Guide_BigIceSealMode}, MyIndex={myIdx}");
                    return;
                }

                if (P1Guide__bigIceSealSafeIsLeftUpRightDown == null)
                {
                    sa.Debug($"扩大大冰封指路失败：没有记录到 47774 安全对角。Mode={P1Guide_BigIceSealMode}, MyIndex={myIdx}");
                    return;
                }

                P1Guide__bigIceSealGuideStarted = true;
                safeIsLeftUpRightDown = P1Guide__bigIceSealSafeIsLeftUpRightDown.Value;
            }

            Vector3? myGuidePos = P1Guide_GetBigIceSealInitialPos(P1Guide_BigIceSealMode, myIdx, safeIsLeftUpRightDown, P1Guide_BigIceSealMtUpperHalfTank);
            if (myGuidePos == null)
            {
                sa.Debug($"扩大大冰封指路失败：没有匹配到点位。Mode={P1Guide_BigIceSealMode}, MyIndex={myIdx}, SafeDiagonal={(safeIsLeftUpRightDown ? "左上右下" : "左下右上")}");
                return;
            }

            lock (P1Guide__bigIceSealLock)
            {
                P1Guide__lastBigIceSealGuidePos = myGuidePos.Value;
                P1Guide__bigIceSealTetherTargets.Clear();
                P1Guide__bigIceSealActive = true;
                P1Guide__bigIceSealSecondGuideDone = false;
                P1Guide__bigIceSealTetherDetectionEnabled = false;
                P1Guide__bigIceSealTetherDetectionWindowStarted = false;
            }

            bool useTankGroupSwapSetting = P1Guide_BigIceSealMode is P1Guide_BigIceSealGuideMode.斜角黑泥 or P1Guide_BigIceSealGuideMode._1A四人分摊_MT组上半场;
            string initialDrawName = useTankGroupSwapSetting ? $"P1_第二次扩大大冰封指路_{P1Guide_BigIceSealMode}_{P1Guide_BigIceSealMtUpperHalfTank}_{myIdx}" : $"P1_第二次扩大大冰封指路_{P1Guide_BigIceSealMode}_{myIdx}";
            var guideDp = sa.WaypointDp(myGuidePos.Value, 5000, 0, initialDrawName);
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, guideDp);
            sa.Debug($"""
            第二次扩大大冰封指路:
            Phase={P1Guide__phase}
            Mode={P1Guide_BigIceSealMode}
            TankGroupSwapSetting={P1Guide_BigIceSealMtUpperHalfTank}
            MyIndex={myIdx}
            SafeDiagonal={(safeIsLeftUpRightDown ? "左上右下" : "左下右上")}
            TargetPoint={myGuidePos.Value}
            DrawName={initialDrawName}
            """);
        });
    }

    [ScriptMethod(name: "P1指路 · P1_神像2指路第二段", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47765"], userControl: false)]
    public void P1Guide_P1_神像2_扩大大冰封结算后开启002D检测(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.2))
            return;
        bool shouldStartWindowTask = false;
        lock (P1Guide__bigIceSealLock)
        {
            if (P1Guide__bigIceSealActive && P1Guide__bigIceSealGuideStarted && !P1Guide__bigIceSealSecondGuideDone && !P1Guide__bigIceSealTetherDetectionWindowStarted)
            {
                P1Guide__bigIceSealTetherDetectionWindowStarted = true;
                P1Guide__bigIceSealTetherDetectionEnabled = false;
                shouldStartWindowTask = true;
            }
        }

        if (!shouldStartWindowTask)
            return;
        sa.Debug("神像2扩大大冰封已结算：5秒后开启002D检测。首个结算 ActionEffect=47765");
        _ = ScriptRuntime.Run(sa, async () =>
        {
            await ScriptRuntime.Delay(sa, 5000);
            lock (P1Guide__bigIceSealLock)
            {
                if (!P1Guide_IsPhase(P1Guide__phase, 1.2) || !P1Guide__bigIceSealActive || P1Guide__bigIceSealSecondGuideDone)
                    return;
                P1Guide__bigIceSealTetherDetectionEnabled = true;
            }

            sa.Debug("神像2第二段002D检测已开启：现在收到自己的002D才会指路。");
        });
    }

    private void P1Guide_SendBigIceSeal002DSecondGuide(ScriptAccessory sa, P1Guide_BigIceSealGuideMode modeSnapshot, double phaseSnapshot, Vector3? firstGuidePosSnapshot)
    {
        int myIdx = sa.GetMyIndex();
        if (myIdx < 0 || myIdx > 7)
        {
            sa.Debug($"扩大大冰封002D第二段失败：自己的 index 异常。MyIndex={myIdx}");
            return;
        }

        Vector3? myGuidePos2 = null;
        if (modeSnapshot == P1Guide_BigIceSealGuideMode.Yan式八人全分摊)
        {
            myGuidePos2 = new Vector3(100.00f, 0.00f, 88.00f);
        }
        else if (firstGuidePosSnapshot != null)
        {
            myGuidePos2 = P1Guide_MoveTowards(firstGuidePosSnapshot.Value, P1Guide_ArenaCenter, 6.50f);
        }

        if (myGuidePos2 == null)
        {
            sa.Debug($"扩大大冰封002D第二段失败：没有第一段安全点。Mode={modeSnapshot}, MyIndex={myIdx}");
            return;
        }

        Vector3 finalGuidePos = myGuidePos2.Value;
        string drawName = $"P1_第二次扩大大冰封指路_002D第二段_{modeSnapshot}_{myIdx}";
        sa.Debug($"第二次扩大大冰封002D第二段已触发：4.5秒后显示指路。Mode={modeSnapshot}, MyIndex={myIdx}, TargetPoint={finalGuidePos}");
        _ = ScriptRuntime.Run(sa, async () =>
        {
            await ScriptRuntime.Delay(sa, 4500);
            if (!P1Guide_IsPhase(P1Guide__phase, 1.2))
            {
                sa.Debug($"扩大大冰封002D第二段跳过：延迟后 Phase={P1Guide__phase}，已经不在神像2。");
                return;
            }

            var guideDp2 = sa.WaypointDp(finalGuidePos, 5000, 0, drawName);
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, guideDp2);
            sa.Debug($"""
            第二次扩大大冰封002D第二段指路:
            Trigger=Self002D_Delay
            Phase={phaseSnapshot}
            CurrentPhase={P1Guide__phase}
            Mode={modeSnapshot}
            MyIndex={myIdx}
            FirstPoint={firstGuidePosSnapshot}
            TargetPoint={finalGuidePos}
            DrawName={drawName}
            """);
        });
    }

    private readonly object P1Guide__statue3ArrowLock = new();
    private int P1Guide__statue3ArrowCount = 0;
    private int? P1Guide__statue3SmallDir4 = null;
    private int? P1Guide__statue3LargeDir4 = null;
    private bool? P1Guide__statue3SmallIsShort = null;
    private bool P1Guide__statue3ArrowGuideSent = false;
    private bool P1Guide__statue3TetherGuideDone = false;
    private const uint P1Guide_Statue3SmallArrowMinStatus = 0x130C;
    private const uint P1Guide_Statue3SmallArrowMaxStatus = 0x130F;
    private static readonly Vector3 P1Guide_Statue3SleepSourcePos = new(107.00f, 8.50f, 43.00f);
    private static readonly Vector3 P1Guide_Statue3CharmSourcePos = new(95f, 27f, 25f);
    [ScriptMethod(name: "P1指路 · P1_神像3_箭头指路", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(4876|4877|4878|4879|5079|5080|5081|5082|130C|130D|130E|130F|13D7|13D8|13D9|13DA)$"])]
    public void P1Guide_P1_神像3_箭头指路(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P1Guide__phase >= 2.0)
            return;
        // 神像3箭头 buff 是神像3专属；如果阶段控制 48370 漏了，用它兜底切到 1.3。
        if (!P1Guide_IsPhase(P1Guide__phase, 1.3))
        {
            P1Guide__phase = 1.3;
            P1Guide__p1StatueCount = Math.Max(P1Guide__p1StatueCount, 3);
            sa.Debug($"神像3箭头触发，兜底修正 Phase=1.3。Old status event entered with Phase={P1Guide__phase}");
        }

        uint targetId = evt.TargetId();
        if (targetId != 0 && targetId != sa.Data.Me)
            return;
        uint statusId = evt.StatusId();
        sa.Debug($"神像3statusID: StatusID={statusId}");
        int? dir4 = P1Guide_GetStatue3ArrowDir4(statusId);
        if (dir4 == null)
        {
            sa.Debug($"神像3箭头记录失败：未知 StatusID={statusId}");
            return;
        }

        uint sourceId = evt.SourceId();
        Vector3 sourcePos = evt.SourcePosition();
        double duration = evt.Duration();
        if (sourceId == 0 || sourcePos == Vector3.Zero || duration > 100)
        {
            sa.Debug($"""
            神像3箭头忽略旧/无效StatusAdd:
            StatusID=0x{statusId:X}
            SourceId=0x{sourceId:X}
            SourcePos={sourcePos}
            Duration={duration}
            Phase={P1Guide__phase}
            """);
            return;
        }

        bool isSmallId = statusId >= P1Guide_Statue3SmallArrowMinStatus && statusId <= P1Guide_Statue3SmallArrowMaxStatus;
        bool shouldSendGuide = false;
        bool sameBuff;
        bool smallIsShort;
        int smallDir4;
        int largeDir4;
        lock (P1Guide__statue3ArrowLock)
        {
            if (P1Guide__statue3ArrowGuideSent)
                return;
            P1Guide__statue3ArrowCount++;
            if (isSmallId)
            {
                P1Guide__statue3SmallDir4 = dir4.Value;
                P1Guide__statue3SmallIsShort = duration < 8.0;
            }
            else
            {
                P1Guide__statue3LargeDir4 = dir4.Value;
            }

            if (P1Guide__statue3ArrowCount < 2)
            {
                sa.Debug($"神像3箭头记录：Count={P1Guide__statue3ArrowCount}, StatusID=0x{statusId:X}, IsSmall={isSmallId}, Dir4={dir4.Value}, Duration={duration}, Phase={P1Guide__phase}");
                return;
            }

            sameBuff = !P1Guide__statue3SmallDir4.HasValue || !P1Guide__statue3LargeDir4.HasValue;
            smallIsShort = P1Guide__statue3SmallIsShort ?? false;
            smallDir4 = P1Guide__statue3SmallDir4 ?? 0;
            largeDir4 = P1Guide__statue3LargeDir4 ?? 0;
            sa.Debug($"神像3箭头记录完毕：Count={P1Guide__statue3ArrowCount}, StatusID=0x{statusId:X}, IsSmall={isSmallId}, Dir4={dir4.Value}, Duration={duration}, sameBuff={sameBuff}, smallIsShort={smallIsShort}, ");
            P1Guide__statue3ArrowGuideSent = true;
            shouldSendGuide = true;
        }

        if (!shouldSendGuide)
            return;
        P1Guide_Statue3ArrowPlan plan = P1Guide_GetStatue3ArrowPlan(P1Guide_Statue3ArrowMode, sameBuff, smallIsShort, smallDir4, largeDir4);
        Vector3 firstPos = P1Guide_RotateStatue3RelativePoint(plan.Dir4, plan.FirstRelative);
        Vector3 secondPos = P1Guide_RotateStatue3RelativePoint(plan.Dir4, plan.SecondRelative);
        var firstDp = sa.WaypointDp(firstPos, 7500, 0, $"P1_神像3_箭头指路_第一段_{P1Guide_Statue3ArrowMode}", new Vector4(0, 1, 0, 1));
        var secondDp = sa.WaypointDp(secondPos, 3000, 7500, $"P1_神像3_箭头指路_第二段_{P1Guide_Statue3ArrowMode}", new Vector4(0, 1, 0, 1));
        var firstToSecondDp = sa.WaypointDp(secondPos, 7500, 0, $"P1_神像3_箭头指路_第一段到第二段提前观察_{P1Guide_Statue3ArrowMode}", new Vector4(1, 1, 1, 1));
        firstToSecondDp.Position = firstPos;
        firstToSecondDp.Owner = 0;
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, firstDp);
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, secondDp);
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, firstToSecondDp);
        sa.Debug($"""
        神像3箭头指路:
        Phase={P1Guide__phase}
        Mode={P1Guide_Statue3ArrowMode}
        SameBuff={sameBuff}
        SmallIsShort={smallIsShort}
        SmallDir4={smallDir4}
        LargeDir4={largeDir4}
        FinalDir4={plan.Dir4}
        FirstRelative={plan.FirstRelative}
        SecondRelative={plan.SecondRelative}
        FirstPoint={firstPos}
        SecondPoint={secondPos}
        Callout={plan.Callout}
        """);
    }

    [ScriptMethod(name: "P1指路 · P1_神像3_魅惑睡眠指路", eventType: EventTypeEnum.Tether, eventCondition: ["Id:002D"])]
    public void P1Guide_P1_神像3_魅惑睡眠指路(Event evt, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P1Guide_IsPhase(P1Guide__phase, 1.3))
            return;
        uint sourceId = evt.SourceId(); // 众神之像
        uint targetId = evt.TargetId(); // 被连线玩家
        if (targetId != sa.Data.Me)
            return;
        int myIdx = sa.GetMyIndex();
        if (myIdx < 0 || myIdx > 7)
        {
            sa.Debug($"神像3 002D指路失败：自己的 index 异常。MyIndex={myIdx}");
            return;
        }

        Vector3 statueSourcePos = evt.SourcePosition();
        P1Guide_Statue3TetherType tetherType = P1Guide_GetStatue3TetherType(statueSourcePos);
        Vector3? wpos = P1Guide_GetStatue3TetherGuidePos(myIdx, tetherType, P1Guide_Statue3TetherMode);
        if (wpos == null)
        {
            sa.Debug($"""
            神像3 002D指路失败：没有匹配到点位或未识别睡眠/魅惑。
            Phase={P1Guide__phase}
            Mode={P1Guide_Statue3TetherMode}
            TetherType={tetherType}
            MyIndex={myIdx}
            SourceId=0x{sourceId:X}
            TargetId=0x{targetId:X}
            StatueSourcePos={statueSourcePos}
            """);
            return;
        }

        lock (P1Guide__statue3ArrowLock)
        {
            if (P1Guide__statue3TetherGuideDone)
                return;
            P1Guide__statue3TetherGuideDone = true;
        }

        var dp = sa.WaypointDp(wpos.Value, 5000, 5000, $"P1_神像3_002D指路_{P1Guide_Statue3TetherMode}_{tetherType}_{myIdx}");
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, dp);
        sa.Debug($"""
        神像3 002D指路:
        Phase={P1Guide__phase}
        Mode={P1Guide_Statue3TetherMode}
        TetherType={tetherType}
        MyIndex={myIdx}
        SourceId=0x{sourceId:X}
        TargetId=0x{targetId:X}
        StatueSourcePos={statueSourcePos}
        TargetPoint={wpos.Value}
        """);
    }

    private void P1Guide_ResetStatue3ArrowState()
    {
        lock (P1Guide__statue3ArrowLock)
        {
            P1Guide__statue3ArrowCount = 0;
            P1Guide__statue3SmallDir4 = null;
            P1Guide__statue3LargeDir4 = null;
            P1Guide__statue3SmallIsShort = null;
            P1Guide__statue3ArrowGuideSent = false;
            P1Guide__statue3TetherGuideDone = false;
        }
    }

    private readonly struct P1Guide_Statue3ArrowPlan
    {
        public P1Guide_Statue3ArrowPlan(int dir4, Vector2 firstRelative, Vector2 secondRelative, string callout)
        {
            Dir4 = dir4;
            FirstRelative = firstRelative;
            SecondRelative = secondRelative;
            Callout = callout;
        }

        public int Dir4 { get; }
        public Vector2 FirstRelative { get; }
        public Vector2 SecondRelative { get; }
        public string Callout { get; }
    }

    private static int? P1Guide_GetStatue3ArrowDir4(uint statusId)
    {
        return statusId switch
        {
            0x130C or 0x13D7 => 0,
            0x130D or 0x13D8 => 2,
            0x130E or 0x13D9 => 3,
            0x130F or 0x13DA => 1,
            _ => null,
        };
    }

    private static P1Guide_Statue3ArrowPlan P1Guide_GetStatue3ArrowPlan(P1Guide_Statue3ArrowGuideMode mode, bool sameBuff, bool smallIsShort, int smallDir4, int largeDir4)
    {
        int dir4;
        Vector2 first;
        Vector2 second;
        string callout;
        switch (mode)
        {
            case P1Guide_Statue3ArrowGuideMode._1A:
                dir4 = sameBuff ? (Math.Max(smallDir4, largeDir4) + 3) % 4 : smallDir4;
                first = sameBuff ? new Vector2(0, -14) : smallIsShort ? new Vector2(6, -9) : new Vector2(0, -8);
                second = sameBuff ? new Vector2(6, -14) : smallIsShort ? new Vector2(0, -8) : new Vector2(6, -9);
                callout = sameBuff ? $"{P1Guide_CardinalDirText(dir4)}外侧放两次" : $"{P1Guide_CardinalDirText(dir4)}内侧，{(smallIsShort ? "先斜后正" : "先正后斜")}";
                break;
            case P1Guide_Statue3ArrowGuideMode._1A改:
                dir4 = sameBuff ? (Math.Max(smallDir4, largeDir4) + 2) % 4 : smallDir4;
                first = sameBuff ? new Vector2(6, -9) : smallIsShort ? new Vector2(0, -8) : new Vector2(0, -14);
                second = sameBuff ? new Vector2(6, -14) : smallIsShort ? new Vector2(0, -14) : new Vector2(0, -8);
                callout = sameBuff ? $"{P1Guide_CardinalDirText(dir4)}斜方向，放两次" : $"{P1Guide_CardinalDirText(dir4)}正方向，{(smallIsShort ? "先近后远" : "先远后近")}";
                break;
            case P1Guide_Statue3ArrowGuideMode.方顺:
                dir4 = sameBuff ? (Math.Max(smallDir4, largeDir4) + 1) % 4 : (largeDir4 + 2) % 4;
                first = sameBuff ? new Vector2(0, -12) : smallIsShort ? new Vector2(6, -12) : new Vector2(12, -12);
                second = sameBuff ? new Vector2(-6, -12) : smallIsShort ? new Vector2(12, -12) : new Vector2(6, -12);
                callout = sameBuff ? $"{P1Guide_CardinalDirText(dir4)}正点放两次" : $"{P1Guide_DiagonalClockwiseDirText(dir4)}，{(smallIsShort ? "先角后边" : "先边后角")}";
                break;
            case P1Guide_Statue3ArrowGuideMode.方逆:
            default:
                dir4 = sameBuff ? (Math.Max(smallDir4, largeDir4) + 3) % 4 : (smallDir4 + 2) % 4;
                first = sameBuff ? new Vector2(0, -12) : smallIsShort ? new Vector2(-12, -12) : new Vector2(-6, -12);
                second = sameBuff ? new Vector2(6, -12) : smallIsShort ? new Vector2(-6, -12) : new Vector2(-12, -12);
                callout = sameBuff ? $"{P1Guide_CardinalDirText(dir4)}正点放两次" : $"{P1Guide_DiagonalCounterClockwiseDirText(dir4)}，{(smallIsShort ? "先角后边" : "先边后角")}";
                break;
        }

        return new P1Guide_Statue3ArrowPlan(dir4, first, second, callout);
    }

    private static Vector3 P1Guide_RotateStatue3RelativePoint(int dir4, Vector2 relative)
    {
        float x = relative.X;
        float z = relative.Y;
        (float rotatedX, float rotatedZ) = ((dir4 % 4 + 4) % 4) switch
        {
            0 => (x, z),
            1 => (z, -x),
            2 => (-x, -z),
            3 => (-z, x),
            _ => (x, z),
        };
        return new Vector3(100.00f + rotatedX, 0.00f, 100.00f + rotatedZ);
    }

    private static string P1Guide_CardinalDirText(int dir4)
    {
        return ((dir4 % 4 + 4) % 4) switch
        {
            0 => "上北",
            1 => "左西",
            2 => "下南",
            3 => "右东",
            _ => "未知",
        };
    }

    private static string P1Guide_DiagonalCounterClockwiseDirText(int dir4)
    {
        return ((dir4 % 4 + 4) % 4) switch
        {
            0 => "左上",
            1 => "左下",
            2 => "右下",
            3 => "右上",
            _ => "未知",
        };
    }

    private static string P1Guide_DiagonalClockwiseDirText(int dir4)
    {
        return ((dir4 % 4 + 4) % 4) switch
        {
            0 => "右上",
            1 => "左上",
            2 => "左下",
            3 => "右下",
            _ => "未知",
        };
    }

    private static P1Guide_Statue3TetherType P1Guide_GetStatue3TetherType(Vector3 statueSourcePos)
    {
        const float deviation = 1.0f;
        if (Vector3.Distance(statueSourcePos, P1Guide_Statue3SleepSourcePos) < deviation)
            return P1Guide_Statue3TetherType.睡眠;
        if (Vector3.Distance(statueSourcePos, P1Guide_Statue3CharmSourcePos) < deviation)
            return P1Guide_Statue3TetherType.魅惑;
        return P1Guide_Statue3TetherType.Unknown;
    }

    private static Vector3? P1Guide_GetStatue3TetherGuidePos(int myIdx, P1Guide_Statue3TetherType tetherType, P1Guide_Statue3TetherGuideMode mode)
    {
        if (myIdx < 0 || myIdx > 7)
            return null;
        if (mode == P1Guide_Statue3TetherGuideMode.全固定)
        {
            return myIdx switch
            {
                0 => new Vector3(100f, 0.00f, 91f),
                1 => new Vector3(109f, 0.00f, 100f),
                2 => new Vector3(85f, 0.00f, 100f),
                3 => new Vector3(100f, 0.00f, 115f),
                4 => new Vector3(91f, 0.00f, 100f),
                5 => new Vector3(100f, 0.00f, 109f),
                6 => new Vector3(100f, 0.00f, 85f),
                7 => new Vector3(115f, 0.00f, 100f),
                _ => null,
            };
        }

        return tetherType switch
        {
            // 魅惑在外：睡眠走内侧，魅惑走外侧。
            // 魅惑在内：睡眠/魅惑点位反过来。
            P1Guide_Statue3TetherType.睡眠 => mode == P1Guide_Statue3TetherGuideMode.魅惑在内 ? P1Guide_GetStatue3TetherOuterPos(myIdx) : P1Guide_GetStatue3TetherInnerPos(myIdx),
            P1Guide_Statue3TetherType.魅惑 => mode == P1Guide_Statue3TetherGuideMode.魅惑在内 ? P1Guide_GetStatue3TetherInnerPos(myIdx) : P1Guide_GetStatue3TetherOuterPos(myIdx),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetStatue3TetherInnerPos(int myIdx)
    {
        return myIdx switch
        {
            0 or 6 => new Vector3(100f, 0.00f, 91f),
            1 or 7 => new Vector3(109f, 0.00f, 100f),
            2 or 4 => new Vector3(91f, 0.00f, 100f),
            3 or 5 => new Vector3(100f, 0.00f, 109f),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetStatue3TetherOuterPos(int myIdx)
    {
        return myIdx switch
        {
            0 or 6 => new Vector3(100f, 0.00f, 85f),
            1 or 7 => new Vector3(115f, 0.00f, 100f),
            2 or 4 => new Vector3(85f, 0.00f, 100f),
            3 or 5 => new Vector3(100f, 0.00f, 115f),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetBigIceSealInitialPos(P1Guide_BigIceSealGuideMode mode, int index, bool safeIsLeftUpRightDown, P1Guide_BigIceSealMtUpperHalfTankMode mtUpperHalfTankMode)
    {
        return mode switch
        {
            P1Guide_BigIceSealGuideMode.斜角黑泥 => P1Guide_GetBigIceSealDiagonalBlackMudPos(index, safeIsLeftUpRightDown, mtUpperHalfTankMode),
            P1Guide_BigIceSealGuideMode._1A四人分摊_TH上半场 => P1Guide_GetBigIceSeal1AThUpperHalfPos(index, safeIsLeftUpRightDown),
            P1Guide_BigIceSealGuideMode._1A四人分摊_MT组上半场 => P1Guide_GetBigIceSeal1AMtUpperHalfPos(index, safeIsLeftUpRightDown, mtUpperHalfTankMode),
            P1Guide_BigIceSealGuideMode._1A四人分摊_T远北奶近南 => P1Guide_GetBigIceSeal1ATFarNorthHealerNearSouthPos(index, safeIsLeftUpRightDown),
            P1Guide_BigIceSealGuideMode.Yan式八人全分摊 => P1Guide_GetBigIceSealYanEightStackPos(safeIsLeftUpRightDown),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetBigIceSealDiagonalBlackMudPos(int index, bool safeIsLeftUpRightDown, P1Guide_BigIceSealMtUpperHalfTankMode mtUpperHalfTankMode)
    {
        int groupIndex = P1Guide_GetBigIceSealTankGroupIndex(index, mtUpperHalfTankMode);
        return groupIndex switch
        {
            2 or 4 => safeIsLeftUpRightDown ? new Vector3(84.39f, 0.00f, 90.18f) : new Vector3(84.30f, 0.00f, 109.84f),
            0 or 6 => safeIsLeftUpRightDown ? new Vector3(90.25f, 0.00f, 83.63f) : new Vector3(109.65f, 0.00f, 84.57f),
            3 or 5 => safeIsLeftUpRightDown ? new Vector3(110.09f, 0.00f, 115.08f) : new Vector3(89.38f, 0.00f, 115.14f),
            1 or 7 => safeIsLeftUpRightDown ? new Vector3(115.83f, 0.00f, 109.33f) : new Vector3(115.92f, 0.00f, 90.07f),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetBigIceSeal1AThUpperHalfPos(int index, bool safeIsLeftUpRightDown)
    {
        return index switch
        {
            0 or 1 or 2 or 3 => safeIsLeftUpRightDown ? new Vector3(99.50f, 0.00f, 81.00f) : new Vector3(100.50f, 0.00f, 81.00f),
            4 or 5 or 6 or 7 => safeIsLeftUpRightDown ? new Vector3(100.00f, 0.00f, 119.50f) : new Vector3(100.00f, 0.00f, 118.50f),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetBigIceSeal1ATFarNorthHealerNearSouthPos(int index, bool safeIsLeftUpRightDown)
    {
        // T远北奶近南：固定 0/1/6/7 去北，2/3/4/5 去南。
        return index switch
        {
            0 or 1 or 6 or 7 => safeIsLeftUpRightDown ? new Vector3(99.50f, 0.00f, 81.00f) : new Vector3(100.50f, 0.00f, 81.00f),
            2 or 3 or 4 or 5 => safeIsLeftUpRightDown ? new Vector3(100.50f, 0.00f, 119f) : new Vector3(100.00f, 0.00f, 118.50f),
            _ => null,
        };
    }

    private static Vector3? P1Guide_GetBigIceSeal1AMtUpperHalfPos(int index, bool safeIsLeftUpRightDown, P1Guide_BigIceSealMtUpperHalfTankMode mtUpperHalfTankMode)
    {
        int groupIndex = P1Guide_GetBigIceSealTankGroupIndex(index, mtUpperHalfTankMode);
        return groupIndex switch
        {
            0 or 2 or 4 or 6 => safeIsLeftUpRightDown ? new Vector3(99.50f, 0.00f, 81.00f) : new Vector3(100.50f, 0.00f, 81.00f),
            1 or 3 or 5 or 7 => safeIsLeftUpRightDown ? new Vector3(100.50f, 0.00f, 119.00f) : new Vector3(99.50f, 0.00f, 119.00f),
            _ => null,
        };
    }

    private static int P1Guide_GetBigIceSealTankGroupIndex(int index, P1Guide_BigIceSealMtUpperHalfTankMode mtUpperHalfTankMode)
    {
        if (mtUpperHalfTankMode == P1Guide_BigIceSealMtUpperHalfTankMode.交换分组_ST上半场)
        {
            return index switch
            {
                0 => 1,
                1 => 0,
                _ => index,
            };
        }

        return index;
    }

    private static Vector3? P1Guide_GetBigIceSealYanEightStackPos(bool safeIsLeftUpRightDown)
    {
        return safeIsLeftUpRightDown ? new Vector3(100.50f, 0.00f, 112.00f) : new Vector3(99.50f, 0.00f, 112.00f);
    }

    private static Vector3 P1Guide_MoveTowards(Vector3 from, Vector3 to, float distance)
    {
        Vector3 dir = to - from;
        dir.Y = 0;
        if (dir.LengthSquared() <= 0.0001f)
            return from;
        dir = Vector3.Normalize(dir);
        return from + dir * distance;
    }

    private static Vector3? P1Guide_Get47784GuidePosForGroup(uint me, List<uint> groupMembers, IReadOnlyList<uint> party, Dictionary<uint, Vector3> targetPositions)
    {
        if (!groupMembers.Contains(me))
            return null;
        if (targetPositions.ContainsKey(me))
            return null;
        var targetedMembers = groupMembers.Where(id => targetPositions.ContainsKey(id)).OrderBy(id => P1Guide_PartyIndex(party, id)).ToList();
        var untargetedMembers = groupMembers.Where(id => !targetPositions.ContainsKey(id)).OrderBy(id => P1Guide_PartyIndex(party, id)).ToList();
        if (targetedMembers.Count != 2 || untargetedMembers.Count != 2)
            return null;
        int myOrder = untargetedMembers.IndexOf(me);
        if (myOrder < 0 || myOrder >= targetedMembers.Count)
            return null;
        uint targetToGo = targetedMembers[myOrder];
        return targetPositions[targetToGo];
    }

    private static Vector3 P1Guide_GetFixedHalfPos(bool isLeftHalf, bool has002D, bool upperLeftHasIce)
    {
        if (isLeftHalf)
        {
            // 0/1/2/3：固定左半场
            if (has002D)
            {
                return upperLeftHasIce ? P1Guide_UpperLeftPoint : P1Guide_UpperLeftAreaUpperPoint;
            }

            // 没002D
            return upperLeftHasIce ? P1Guide_LowerLeftPoint : P1Guide_UpperLeftPoint;
        }

        // 4/5/6/7：固定右半场
        if (has002D)
        {
            return upperLeftHasIce ? P1Guide_UpperRightAreaUpperPoint : P1Guide_UpperRightPoint;
        }

        // 没002D
        return upperLeftHasIce ? P1Guide_UpperRightPoint : P1Guide_LowerRightPoint;
    }

    private static int P1Guide_PartyIndex(IReadOnlyList<uint> party, uint playerId)
    {
        for (int i = 0; i < party.Count; i++)
        {
            if (party[i] == playerId)
                return i;
        }

        return -1;
    }

    private static bool P1Guide_IsPhase(double current, double target)
    {
        return Math.Abs(current - target) < 0.0001;
    }

    private static bool P1Guide_IsLeftUpRightDownByRotation(float rotation)
    {
        double degree = rotation * 180.0 / Math.PI;
        degree = (degree % 360.0 + 360.0) % 360.0;
        double distanceTo45Or225 = Math.Min(P1Guide_AngleDistance(degree, 45.0), P1Guide_AngleDistance(degree, 225.0));
        double distanceTo135Or315 = Math.Min(P1Guide_AngleDistance(degree, 135.0), P1Guide_AngleDistance(degree, 315.0));
        return distanceTo45Or225 <= distanceTo135Or315;
    }

    private static double P1Guide_AngleDistance(double a, double b)
    {
        double diff = Math.Abs(a - b) % 360.0;
        return diff > 180.0 ? 360.0 - diff : diff;
    }
#endregion P1 指路
    [ScriptMethod(name:"P2 (阶段控制)",
            eventType:EventTypeEnum.PlayActionTimeline,
            eventCondition:["Id:4565"],
            userControl:false)]

        public void P2_阶段控制(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=1&&!skipPhaseChecks) {

                return;

            }
            
            if(!string.Equals(@event["SourceDataId"],"19506")) {

                return;

            }
            
            if(!preserveDrawingsWhileSwitchingPhase) {
                
                accessory.Method.RemoveDraw(".*");
                
            }

            majorPhase=2;
            phase=1;
            
            if(enableDebugLogging) {
                
                accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
                
            }

        }

    [ScriptMethod(name:"P2 终末双腕 (范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:49740"])]

        public void P2_终末双腕_范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["TargetId"],out var targetId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Scale=new(5);
            currentProperties.Owner=targetId;
            currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
            currentProperties.DestoryAt=5000;
            
            accessory.Method.SendDraw(DrawModeEnum.Default,DrawTypeEnum.Circle,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世 (阶段控制)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:47804"],
            userControl:false)]

        public void P2_遗弃末世_阶段控制(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=1&&!skipPhaseChecks) {

                return;

            }
            
            phase=2;
            
            if(enableDebugLogging) {
                
                accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
                
            }

        }

    private bool groupPartyMembersAtBeginning(ScriptAccessory accessory) {
            
            int[][] group=[[0,2],
                           [1,3],
                           [4,6],
                           [5,7]];

            for(int i=0;i<4;++i) {

                int member1=group[i][0];
                int member2=group[i][1];

                if(phase2sub2_iconType[member1]==Phase2Sub2_IconTypes.STACK
                   ||
                   phase2sub2_iconType[member2]==Phase2Sub2_IconTypes.STACK) {

                    phase2sub2_groupA.Add(member1);
                    phase2sub2_groupA.Add(member2);
                    
                    if(phase2sub2_iconType[member1]==Phase2Sub2_IconTypes.FAN) {

                        initialLeftStack=member2;

                    }
                    
                    if(phase2sub2_iconType[member2]==Phase2Sub2_IconTypes.FAN) {

                        initialLeftStack=member1;

                    }
                    
                    if(phase2sub2_iconType[member1]==Phase2Sub2_IconTypes.SPREAD) {

                        initialRightStack=member2;

                    }
                    
                    if(phase2sub2_iconType[member2]==Phase2Sub2_IconTypes.SPREAD) {

                        initialRightStack=member1;

                    }

                }

                else {
                    
                    phase2sub2_groupB.Add(member1);
                    phase2sub2_groupB.Add(member2);

                    if(isMelee(member1)) {
                        
                        if(phase2sub2_iconType[member1]==Phase2Sub2_IconTypes.FAN) {

                            initialUpperFan=member1;

                        }
                        
                        if(phase2sub2_iconType[member1]==Phase2Sub2_IconTypes.SPREAD) {

                            initialUpperSpread=member1;

                        }
                        
                    }
                    
                    if(isMelee(member2)) {
                        
                        if(phase2sub2_iconType[member2]==Phase2Sub2_IconTypes.FAN) {

                            initialUpperFan=member2;

                        }
                        
                        if(phase2sub2_iconType[member2]==Phase2Sub2_IconTypes.SPREAD) {

                            initialUpperSpread=member2;

                        }
                        
                    }
                    
                }
                
            }

            if(enableDebugLogging) {
                        
                accessory.Log.Debug($"""
                                     phase2sub2_groupA:{string.Join(",",phase2sub2_groupA)}
                                     initialLeftStack={initialLeftStack},initialRightStack={initialRightStack}
                                     phase2sub2_groupB:{string.Join(",",phase2sub2_groupB)}
                                     initialUpperFan={initialUpperFan},initialUpperSpread={initialUpperSpread}
                                     """);
                        
            }

            if(phase2sub2_groupA.Count==4
               &&
               phase2sub2_groupB.Count==4
               &&
               !(phase2sub2_groupA.ToHashSet().Overlaps(phase2sub2_groupB.ToHashSet()))) {

                return true;

            }

            else {

                return false;

            }

        }

    private bool scanAndSort(bool isGroupA,int discretizedGap,ScriptAccessory accessory) {
            
            if(discretizedGap<0||discretizedGap>7) {

                return false;

            }

            if(isGroupA) {
                
                phase2sub2_groupA.Sort((x,y) => {

                    var xObject=accessory.Data.Objects.SearchById(accessory.Data.PartyList[x]);
                    
                    if(xObject==null||!xObject.IsValid()) {
                        
                        accessory.Log.Error($"An invalid object occurred while sorting.\nThe party index is {x}.");

                        return -1;

                    }
                    
                    var yObject=accessory.Data.Objects.SearchById(accessory.Data.PartyList[y]);
                    
                    if(yObject==null||!yObject.IsValid()) {
                        
                        accessory.Log.Error($"An invalid object occurred while sorting.\nThe party index is {y}.");

                        return 1;

                    }

                    Vector3 xRelativePosition=rotatePosition(xObject.Position,ARENA_CENTER,-Math.PI/4*discretizedGap);
                    Vector3 yRelativePosition=rotatePosition(yObject.Position,ARENA_CENTER,-Math.PI/4*discretizedGap);

                    if(xRelativePosition.X>yRelativePosition.X) {

                        return -1;

                    }

                    if(xRelativePosition.X<yRelativePosition.X) {

                        return 1;

                    }

                    return 0;

                });

                if(enableDebugLogging) {

                    accessory.Log.Debug($"""
                                         Group A has been sorted.
                                         discretizedGap={discretizedGap}
                                         phase2sub2_groupA:{string.Join(",",phase2sub2_groupA)}
                                         """);

                }
                
            }

            else {
                
                phase2sub2_groupB.Sort((x,y) => {

                    var xObject=accessory.Data.Objects.SearchById(accessory.Data.PartyList[x]);
                    
                    if(xObject==null||!xObject.IsValid()) {
                        
                        accessory.Log.Error($"An invalid object occurred while sorting.\nThe party index is {x}.");

                        return -1;

                    }
                    
                    var yObject=accessory.Data.Objects.SearchById(accessory.Data.PartyList[y]);
                    
                    if(yObject==null||!yObject.IsValid()) {
                        
                        accessory.Log.Error($"An invalid object occurred while sorting.\nThe party index is {y}.");

                        return 1;

                    }

                    Vector3 xRelativePosition=rotatePosition(xObject.Position,ARENA_CENTER,-Math.PI/4*discretizedGap);
                    Vector3 yRelativePosition=rotatePosition(yObject.Position,ARENA_CENTER,-Math.PI/4*discretizedGap);

                    if(xRelativePosition.X>yRelativePosition.X) {

                        return -1;

                    }

                    if(xRelativePosition.X<yRelativePosition.X) {

                        return 1;

                    }

                    return 0;

                });
                
                if(enableDebugLogging) {

                    accessory.Log.Debug($"""
                                         Group B has been sorted.
                                         discretizedGap={discretizedGap}
                                         phase2sub2_groupB:{string.Join(",",phase2sub2_groupB)}
                                         """);

                }
                
            }

            return true;

        }

    [ScriptMethod(name:"P2 遗弃末世 咏唱危机 (数据收集)",
            eventType:EventTypeEnum.TargetIcon,
            eventCondition:["Id:regex:^(02CD|02CC|02CB)$"],
            userControl:false)]

        public void P2_遗弃末世_咏唱危机_数据收集(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }

            if(phase2sub2_iconUpdateCounter>=8+4*6) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["TargetId"],out var targetId)) {
                
                return;
                
            }
            
            int targetIndex=accessory.Data.PartyList.IndexOf(((uint)targetId));
            
            if(!isLegalPartyIndex(targetIndex)) {

                return;

            }

            lock(phase2sub2_iconType) {

                bool validUpdate=false;
                
                if(string.Equals(@event["Id"],"02CD")) {

                    phase2sub2_iconType[targetIndex]=Phase2Sub2_IconTypes.FAN;

                    validUpdate=true;

                }
                
                if(string.Equals(@event["Id"],"02CC")) {

                    phase2sub2_iconType[targetIndex]=Phase2Sub2_IconTypes.SPREAD;
                    
                    validUpdate=true;

                }
                
                if(string.Equals(@event["Id"],"02CB")) {

                    phase2sub2_iconType[targetIndex]=Phase2Sub2_IconTypes.STACK;
                    
                    validUpdate=true;

                }

                if(validUpdate) {

                    Interlocked.Increment(ref phase2sub2_iconUpdateCounter);

                    if(phase2sub2_iconUpdateCounter>=8) {

                        if(phase2sub2_iconUpdateCounter==8) {

                            if(!groupPartyMembersAtBeginning(accessory)) {

                                return;

                            }

                            phase2sub2_roundSemaphore[0].Set();
                            
                            if(enableDebugLogging) {
                                
                                accessory.Log.Debug($"""
                                                     phase2sub2_iconType:{string.Join(",",phase2sub2_iconType)}
                                                     The initialization (Round 0) semaphore has been signalled.
                                                     """);
                                
                            }

                        }

                        else {

                            int updateCountAfterInitialization=phase2sub2_iconUpdateCounter-8;

                            if(updateCountAfterInitialization%4==0) {

                                int lastRound=updateCountAfterInitialization/4;

                                if(new List<int>{1,2,3}.Contains(lastRound)) {

                                    scanAndSort(true,phase2sub2_discretizedTowerGap[lastRound],accessory);

                                }
                                
                                if(new List<int>{4,5,6}.Contains(lastRound)) {

                                    scanAndSort(false,phase2sub2_discretizedTowerGap[lastRound],accessory);

                                }
                                
                                phase2sub2_roundSemaphore[lastRound].Set();
                                
                                if(enableDebugLogging) {

                                    accessory.Log.Debug($"""
                                                        updateCountAfterInitialization={updateCountAfterInitialization}
                                                        currentRound={lastRound}
                                                        Round {lastRound} semaphore has been signalled.
                                                        """);

                                }
                                
                            }

                        }
                        
                    }

                }
                
            }

        }

    private int getDiscretizedTowerGap(int discretizedTower1,int discretizedTower2) {

            int result=-1;
            
            if(discretizedTower1<0||discretizedTower1>7) {

                return result;

            }
            
            if(discretizedTower2<0||discretizedTower2>7) {

                return result;

            }

            if(Math.Abs(discretizedTower1-discretizedTower2)==2) {

                result=((discretizedTower1+discretizedTower2)/2+16)%8;

            }
            
            if(Math.Abs(discretizedTower1-discretizedTower2)==6) {

                result=((discretizedTower1+discretizedTower2+8)/2+16)%8;

            }

            return result;

        }

    [ScriptMethod(name:"P2 遗弃末世 塔 (数据收集)",
            eventType:EventTypeEnum.EnvControl,
            eventCondition:["Flag:2"],
            userControl:false)]

        public void P2_遗弃末世_塔_数据收集(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }

            if(phase2sub2_towerCounter>=16) {

                return;

            }
            
            if(!convertStringToSignedInteger(@event["Index"], out var index)) {
                
                return;
                
            }

            if(index<1||index>8) {

                return;

            }

            lock(phase2sub2_discretizedTowerGap) {

                Interlocked.Increment(ref phase2sub2_towerCounter);

                if(phase2sub2_towerCounter%2==1) {

                    phase2sub2_discretizedPositionOfLastTower=(index-1+8)%8;

                }
                
                if(phase2sub2_towerCounter%2==0) {

                    int discretizedPositionOfCurrentTower=(index-1+8)%8;
                    int currentRound=phase2sub2_towerCounter/2;

                    phase2sub2_discretizedTowerGap[currentRound]=getDiscretizedTowerGap(phase2sub2_discretizedPositionOfLastTower,discretizedPositionOfCurrentTower);

                    if(phase2sub2_discretizedTowerGap[currentRound]==-1) {

                        return;

                    }

                    if(currentRound==1) {

                        phase2sub2_discretizedTowerGap1Semaphore.Set();
                        
                        if(enableDebugLogging) {

                            accessory.Log.Debug($"""
                                                 phase2sub2_towerCounter={phase2sub2_towerCounter}
                                                 currentRound={currentRound}
                                                 phase2sub2_discretizedPositionOfLastTower={phase2sub2_discretizedPositionOfLastTower}
                                                 discretizedPositionOfCurrentTower={discretizedPositionOfCurrentTower}
                                                 phase2sub2_discretizedTowerGap[{currentRound}]={phase2sub2_discretizedTowerGap[currentRound]}
                                                 The gap 1 semaphore has been signalled.
                                                 """);

                        }

                    }

                    if(currentRound==2) {

                        int trend=phase2sub2_discretizedTowerGap[2]-phase2sub2_discretizedTowerGap[1];

                        if(trend==-7) {

                            trend=1;

                        }
                        
                        if(trend==7) {

                            trend=-1;

                        }

                        for(int i=3;i<phase2sub2_discretizedTowerGap.Length;++i) {

                            phase2sub2_discretizedTowerGap[i]=(phase2sub2_discretizedTowerGap[i-1]+trend+16)%8;

                        }

                        phase2sub2_discretizedTowerGap2Semaphore.Set();
                        
                        if(enableDebugLogging) {

                            accessory.Log.Debug($"""
                                                 phase2sub2_towerCounter={phase2sub2_towerCounter}
                                                 currentRound={currentRound}
                                                 phase2sub2_discretizedPositionOfLastTower={phase2sub2_discretizedPositionOfLastTower}
                                                 discretizedPositionOfCurrentTower={discretizedPositionOfCurrentTower}
                                                 trend={trend}
                                                 phase2sub2_discretizedTowerGap:{string.Join(",",phase2sub2_discretizedTowerGap)}
                                                 The gap 2 semaphore has been signalled.
                                                 """);

                        }

                    }

                }

            }
            
        }

    [ScriptMethod(name:"P2 遗弃末世 (指路,第1轮)",
            eventType:EventTypeEnum.ActionEffect,
            eventCondition:["ActionId:47804"],
            suppress:COMMON_INTERVAL)]

        public void P2_遗弃末世_指路_第1轮(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            int myIndex=accessory.Data.PartyList.IndexOf(accessory.Data.Me);
            
            if(!isLegalPartyIndex(myIndex)) {

                return;

            }
            
            bool signalled=phase2sub2_roundSemaphore[0].WaitOne(1500+COMMON_INTERVAL);

            if(!signalled) {

                return;

            }
            
            signalled=phase2sub2_discretizedTowerGap1Semaphore.WaitOne(1500+COMMON_INTERVAL);

            if(!signalled) {

                return;

            }
            
            Vector3 myPosition=ARENA_CENTER;

            if(phase2sub2_groupA.Contains(myIndex)) {

                if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {
                    
                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_FAN:PHASE2_SUB2_UPTIME_ODD_FAN);
                    
                }
                
                if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {
                    
                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_SPREAD:PHASE2_SUB2_UPTIME_ODD_SPREAD);
                    
                }
                
                if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.STACK) {

                    if(myIndex==initialLeftStack) {
                        
                        myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_LEFT_STACK:PHASE2_SUB2_UPTIME_ODD_LEFT_STACK);
                        
                    }
                    
                    if(myIndex==initialRightStack) {
                        
                        myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RIGHT_STACK:PHASE2_SUB2_UPTIME_ODD_RIGHT_STACK);
                        
                    }
                    
                }
                
            }

            if(phase2sub2_groupB.Contains(myIndex)) {

                if(isTank(myIndex)) {

                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_TANK:PHASE2_SUB2_UPTIME_ODD_TANK);

                }
                
                if(isHealer(myIndex)) {

                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_HEALER:PHASE2_SUB2_UPTIME_ODD_HEALER);

                }
                
                if(isMeleeDps(myIndex)) {

                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_MELEE_DPS:PHASE2_SUB2_UPTIME_ODD_MELEE_DPS);

                }
                
                if(isRangedDps(myIndex)) {

                    myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RANGED_DPS:PHASE2_SUB2_UPTIME_ODD_RANGED_DPS);

                }
                
            }

            if(Vector3.Distance(myPosition,ARENA_CENTER)<COMMON_DEVIATION) {

                return;

            }

            else {

                myPosition=rotatePosition(myPosition,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[1]);

            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Name="P2_遗弃末世_指路_第1轮";
            currentProperties.Scale=new(2);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.TargetPosition=myPosition;
            currentProperties.ScaleMode|=ScaleMode.YByDistance;
            currentProperties.Color=UnifiedGuidanceColor;
            currentProperties.DestoryAt=10750;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世 (指路,第2轮到第8轮)",
            eventType:EventTypeEnum.ActionEffect,
            eventCondition:["ActionId:47806"])]

        public void P2_遗弃末世_指路_第2轮到第8轮(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!string.Equals(@event["TargetIndex"],"1")) {

                return;

            }

            if(phase2sub2_pathOfLightCounter>=2*8) {

                return;

            }

            bool lastRoundEnded=false;
            int lastRound=0;

            lock(PHASE2_SUB2_PATH_OF_LIGHT_COUNTER_LOCK) {

                Interlocked.Increment(ref phase2sub2_pathOfLightCounter);

                if(phase2sub2_pathOfLightCounter%2==0) {

                    lastRoundEnded=true;
                    lastRound=phase2sub2_pathOfLightCounter/2;
                                
                    if(enableDebugLogging) {

                        accessory.Log.Debug($"""
                                             phase2sub2_pathOfLightCounter={phase2sub2_pathOfLightCounter}
                                             lastRoundEnded={lastRoundEnded}
                                             lastRound={lastRound}
                                             """);

                    }
                    
                }

            }

            if(lastRoundEnded
               &&
               (1<=lastRound&&lastRound<=8)) {

                if(1<=lastRound&&lastRound<=6) {
                    
                    bool signalled=phase2sub2_roundSemaphore[lastRound].WaitOne(625+COMMON_INTERVAL);

                    if(!signalled) {

                        return;

                    }

                    if(lastRound==1) {
                        
                        signalled=phase2sub2_discretizedTowerGap2Semaphore.WaitOne(COMMON_INTERVAL);

                        if(!signalled) {

                            return;

                        }
                        
                    }
                    
                }
                
                phase2sub2_allThingsEndingSemaphore.Reset();
                
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路1_第{lastRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路2_第{lastRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路3_第{lastRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_指路辅助线1_第{lastRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_指路辅助线2_第{lastRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_指路_第{lastRound}轮");

                if(lastRound==3) {

                    P2_遗弃末世_指路_第4轮(accessory);

                    return;

                }

                if(lastRound==8) {

                    P2_遗弃末世_指路_末尾(accessory);

                    return;

                }

                P2_遗弃末世_指路(lastRound+1,accessory);
                
            }

        }

    private void P2_遗弃末世_指路_第4轮(ScriptAccessory accessory) {
            
            int myIndex=accessory.Data.PartyList.IndexOf(accessory.Data.Me);
            
            if(!isLegalPartyIndex(myIndex)) {

                return;

            }
            
            Vector3 myPosition=ARENA_CENTER;

            if(phase2sub2_groupB.Contains(myIndex)) {
                
                if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {

                    if(myIndex==initialUpperFan) {
                        
                        myPosition=PHASE2_SUB2_EVEN_LEFT_FAN;
                        
                    }

                    else {
                        
                        myPosition=PHASE2_SUB2_EVEN_RIGHT_FAN;
                        
                    }
                    
                }
                
                if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {

                    if(myIndex==initialUpperSpread) {
                        
                        myPosition=PHASE2_SUB2_EVEN_RIGHT_SPREAD;
                        
                    }

                    else {
                        
                        myPosition=PHASE2_SUB2_EVEN_LEFT_SPREAD;
                        
                    }
                    
                }
                
            }

            if(phase2sub2_groupA.Contains(myIndex)) {

                if(isTank(myIndex)) {

                    myPosition=PHASE2_SUB2_EVEN_TANK;

                }
                
                if(isHealer(myIndex)) {

                    myPosition=PHASE2_SUB2_EVEN_HEALER;

                }
                
                if(isMeleeDps(myIndex)) {

                    myPosition=PHASE2_SUB2_EVEN_MELEE_DPS;

                }
                
                if(isRangedDps(myIndex)) {

                    myPosition=PHASE2_SUB2_EVEN_RANGED_DPS;

                }
                
            }

            if(Vector3.Distance(myPosition,ARENA_CENTER)<COMMON_DEVIATION) {

                return;

            }

            else {
                
                myPosition=rotatePosition(myPosition,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[4]);
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();    

            currentProperties.Name="P2_遗弃末世_指路_第4轮";
            currentProperties.Scale=new(2);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.TargetPosition=myPosition;
            currentProperties.ScaleMode|=ScaleMode.YByDistance;
            currentProperties.Color=UnifiedGuidanceColor;
            currentProperties.DestoryAt=MAXIMUM_DURATION;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);

            if(phase2sub2_spellwaveAuxiliaryLines) {
                
                Vector3 fanPosition1=PHASE2_SUB2_EVEN_LEFT_FAN;
                Vector3 fanPosition2=PHASE2_SUB2_EVEN_RIGHT_FAN;
                
                fanPosition1=rotatePosition(fanPosition1,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[4]);
                fanPosition2=rotatePosition(fanPosition2,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[4]);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_指路辅助线1_第4轮";
                currentProperties.Scale=new(0.5f);
                currentProperties.Position=fanPosition1;
                currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_指路辅助线2_第4轮";
                currentProperties.Scale=new(0.5f);
                currentProperties.Position=fanPosition2;
                currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);
                
            }
            
        }

    private void P2_遗弃末世_指路_末尾(ScriptAccessory accessory) {
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Name="P2_遗弃末世_消灭之脚指路1_末尾";
            currentProperties.Scale=new(2);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.TargetPosition=PHASE2_SUB2_RAW_TOWER_POSITION;
            currentProperties.ScaleMode|=ScaleMode.YByDistance;
            currentProperties.Color=UnifiedGuidanceColor;
            currentProperties.DestoryAt=MAXIMUM_DURATION;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
                
            currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Name="P2_遗弃末世_消灭之脚指路2_末尾";
            currentProperties.Scale=new(20);
            currentProperties.Radian=((float)(convertDegreesToRadians(5)));
            currentProperties.Position=ARENA_CENTER;
            currentProperties.TargetPosition=PHASE2_SUB2_RAW_TOWER_POSITION;
            currentProperties.Color=accessory.Data.DefaultSafeColor;
            currentProperties.DestoryAt=MAXIMUM_DURATION;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Fan,currentProperties);
            
            phase2sub2_allThingsEndingSemaphore.WaitOne(6375+COMMON_INTERVAL);

            accessory.Method.RemoveDraw("P2_遗弃末世_消灭之脚指路1_末尾");
            accessory.Method.RemoveDraw("P2_遗弃末世_消灭之脚指路2_末尾");
            
            currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Name="P2_遗弃末世_消灭之脚指路3_末尾";
            currentProperties.Scale=new(2);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.ScaleMode|=ScaleMode.YByDistance;
            currentProperties.Color=UnifiedGuidanceColor;
            currentProperties.DestoryAt=5000;

            if(isFuturesEnd) {
                
                currentProperties.TargetPosition=rotatePosition(PHASE2_SUB2_RAW_TOWER_POSITION,ARENA_CENTER,Math.PI);
                
            }

            else {
                
                currentProperties.TargetPosition=PHASE2_SUB2_RAW_TOWER_POSITION;
                
            }
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
            
        }

    private bool? isOnLeftInGroup(int targetIndex,ScriptAccessory accessory) {

            if(!isLegalPartyIndex(targetIndex)) {

                return null;

            }

            if(!phase2sub2_groupA.Contains(targetIndex)&&!phase2sub2_groupB.Contains(targetIndex)) {

                return null;

            }

            if(phase2sub2_groupA.Contains(targetIndex)&&phase2sub2_groupB.Contains(targetIndex)) {

                return null;

            }

            Phase2Sub2_IconTypes targetIcon=phase2sub2_iconType[targetIndex];

            if(targetIcon==Phase2Sub2_IconTypes.UNKNOWN) {

                return null;

            }

            if(phase2sub2_groupA.Contains(targetIndex)) {

                for(int i=0;i<phase2sub2_groupA.Count;++i) {

                    if(phase2sub2_iconType[phase2sub2_groupA[i]]==targetIcon) {

                        if(phase2sub2_groupA[i]==targetIndex) {
                            
                            if(enableDebugLogging) {

                                accessory.Log.Debug($"""
                                                     Party member {targetIndex} is in Group A.
                                                     targetIcon={targetIcon}
                                                     The first party member with the same icon is {phase2sub2_groupA[i]}.
                                                     Party member {targetIndex} should take the left spot.
                                                     """);

                            }

                            return true;

                        }

                        else {
                            
                            if(enableDebugLogging) {

                                accessory.Log.Debug($"""
                                                     Party member {targetIndex} is in Group A.
                                                     targetIcon={targetIcon}
                                                     The first party member with the same icon is {phase2sub2_groupA[i]}.
                                                     Party member {targetIndex} should take the right spot.
                                                     """);

                            }

                            return false;

                        }
                        
                    }
                    
                }
                
            }
            
            if(phase2sub2_groupB.Contains(targetIndex)) {
                
                for(int i=0;i<phase2sub2_groupB.Count;++i) {
                    
                    if(phase2sub2_iconType[phase2sub2_groupB[i]]==targetIcon) {
                        
                        if(phase2sub2_groupB[i]==targetIndex) {
                            
                            if(enableDebugLogging) {

                                accessory.Log.Debug($"""
                                                     Party member {targetIndex} is in Group B.
                                                     targetIcon={targetIcon}
                                                     The first party member with the same icon is {phase2sub2_groupB[i]}.
                                                     Party member {targetIndex} should take the left spot.
                                                     """);

                            }

                            return true;

                        }

                        else {
                            
                            if(enableDebugLogging) {

                                accessory.Log.Debug($"""
                                                     Party member {targetIndex} is in Group B.
                                                     targetIcon={targetIcon}
                                                     The first party member with the same icon is {phase2sub2_groupB[i]}.
                                                     Party member {targetIndex} should take the right spot.
                                                     """);

                            }

                            return false;

                        }
                        
                    }
                    
                }
                
            }

            return null;

        }

    private void P2_遗弃末世_指路(int currentRound,ScriptAccessory accessory) {

            if(currentRound<2||currentRound==4||currentRound>8) {

                return;

            }
            
            int myIndex=accessory.Data.PartyList.IndexOf(accessory.Data.Me);
            
            if(!isLegalPartyIndex(myIndex)) {

                return;

            }
            
            Vector3 myPosition=ARENA_CENTER;

            if(currentRound%2==1) {

                if(phase2sub2_isGroupARound[currentRound]) {
                    
                    if(phase2sub2_groupA.Contains(myIndex)) {

                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {
                    
                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_FAN:PHASE2_SUB2_UPTIME_ODD_FAN);
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {
                    
                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_SPREAD:PHASE2_SUB2_UPTIME_ODD_SPREAD);
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.STACK) {

                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_LEFT_STACK:PHASE2_SUB2_UPTIME_ODD_LEFT_STACK);
                        
                            }
                    
                            else {
                        
                                myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RIGHT_STACK:PHASE2_SUB2_UPTIME_ODD_RIGHT_STACK);
                        
                            }
                    
                        }
                
                    }
                    
                    if(phase2sub2_groupB.Contains(myIndex)) {

                        if(isTank(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_TANK:PHASE2_SUB2_UPTIME_ODD_TANK);

                        }
                
                        if(isHealer(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_HEALER:PHASE2_SUB2_UPTIME_ODD_HEALER);

                        }
                
                        if(isMeleeDps(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_MELEE_DPS:PHASE2_SUB2_UPTIME_ODD_MELEE_DPS);

                        }
                
                        if(isRangedDps(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RANGED_DPS:PHASE2_SUB2_UPTIME_ODD_RANGED_DPS);

                        }
                
                    }
                    
                }

                else {
                    
                    if(phase2sub2_groupB.Contains(myIndex)) {

                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {
                    
                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_FAN:PHASE2_SUB2_UPTIME_ODD_FAN);
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {
                    
                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_SPREAD:PHASE2_SUB2_UPTIME_ODD_SPREAD);
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.STACK) {

                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_LEFT_STACK:PHASE2_SUB2_UPTIME_ODD_LEFT_STACK);
                        
                            }
                    
                            else {
                        
                                myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RIGHT_STACK:PHASE2_SUB2_UPTIME_ODD_RIGHT_STACK);
                        
                            }
                    
                        }
                
                    }
                    
                    if(phase2sub2_groupA.Contains(myIndex)) {

                        if(isTank(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_TANK:PHASE2_SUB2_UPTIME_ODD_TANK);

                        }
                
                        if(isHealer(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_HEALER:PHASE2_SUB2_UPTIME_ODD_HEALER);

                        }
                
                        if(isMeleeDps(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_MELEE_DPS:PHASE2_SUB2_UPTIME_ODD_MELEE_DPS);

                        }
                
                        if(isRangedDps(myIndex)) {

                            myPosition=(phase2sub2_strat==Phase2Sub2_Strats.原版?PHASE2_SUB2_ODD_RANGED_DPS:PHASE2_SUB2_UPTIME_ODD_RANGED_DPS);

                        }
                
                    }
                    
                }
                
            }

            if(currentRound%2==0) {

                if(phase2sub2_isGroupARound[currentRound]) {
                    
                    if(phase2sub2_groupA.Contains(myIndex)) {
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {

                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=PHASE2_SUB2_EVEN_LEFT_FAN;
                        
                            }
                    
                            else {
                        
                                myPosition=PHASE2_SUB2_EVEN_RIGHT_FAN;
                        
                            }
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {
                            
                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=PHASE2_SUB2_EVEN_LEFT_SPREAD;
                        
                            }
                    
                            else {
                        
                                myPosition=PHASE2_SUB2_EVEN_RIGHT_SPREAD;
                        
                            }
                    
                        }
                
                    }

                    if(phase2sub2_groupB.Contains(myIndex)) {

                        if(isTank(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_TANK;

                        }
                
                        if(isHealer(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_HEALER;

                        }
                
                        if(isMeleeDps(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_MELEE_DPS;

                        }
                
                        if(isRangedDps(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_RANGED_DPS;

                        }
                
                    }
                    
                }

                else {
                    
                    if(phase2sub2_groupB.Contains(myIndex)) {
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.FAN) {

                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=PHASE2_SUB2_EVEN_LEFT_FAN;
                        
                            }
                    
                            else {
                        
                                myPosition=PHASE2_SUB2_EVEN_RIGHT_FAN;
                        
                            }
                    
                        }
                
                        if(phase2sub2_iconType[myIndex]==Phase2Sub2_IconTypes.SPREAD) {
                            
                            bool? rawResult=isOnLeftInGroup(myIndex,accessory);
                            bool isOnLeft=false;

                            if(rawResult==null) {

                                return;

                            }

                            else {
                                
                                isOnLeft=((bool)(rawResult));
                                
                            }

                            if(isOnLeft) {
                        
                                myPosition=PHASE2_SUB2_EVEN_LEFT_SPREAD;
                        
                            }
                    
                            else {
                        
                                myPosition=PHASE2_SUB2_EVEN_RIGHT_SPREAD;
                        
                            }
                    
                        }
                
                    }

                    if(phase2sub2_groupA.Contains(myIndex)) {

                        if(isTank(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_TANK;

                        }
                
                        if(isHealer(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_HEALER;

                        }
                
                        if(isMeleeDps(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_MELEE_DPS;

                        }
                
                        if(isRangedDps(myIndex)) {

                            myPosition=PHASE2_SUB2_EVEN_RANGED_DPS;

                        }
                
                    }
                    
                }
                
            }
            
            if(enableDebugLogging) {

                accessory.Log.Debug($"""
                                     currentRound={currentRound}
                                     phase2sub2_isGroupARound[{currentRound}]={phase2sub2_isGroupARound[currentRound]}
                                     myIndex={myIndex}
                                     phase2sub2_iconType[{myIndex}]={phase2sub2_iconType[myIndex]}.
                                     myPosition={myPosition}
                                     """);

            }

            
            if(Vector3.Distance(myPosition,ARENA_CENTER)<COMMON_DEVIATION) {

                return;

            }
            
            else {

                myPosition=rotatePosition(myPosition,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[currentRound]);

            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();
            
            if(currentRound%2==1) {

                Vector3 baitPosition=PHASE2_SUB2_RAW_TOWER_POSITION;
                
                if(isFuturesEnd) {
                
                    baitPosition=rotatePosition(PHASE2_SUB2_RAW_TOWER_POSITION,ARENA_CENTER,Math.PI);
                
                }
                
                baitPosition=rotatePosition(baitPosition,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[currentRound]);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_消灭之脚指路1_第{currentRound}轮";
                currentProperties.Scale=new(2);
                currentProperties.Owner=accessory.Data.Me;
                currentProperties.TargetPosition=baitPosition;
                currentProperties.ScaleMode|=ScaleMode.YByDistance;
                currentProperties.Color=UnifiedGuidanceColor;
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_消灭之脚指路2_第{currentRound}轮";
                currentProperties.Scale=new(20);
                currentProperties.Radian=((float)(convertDegreesToRadians(5)));
                currentProperties.Position=ARENA_CENTER;
                currentProperties.TargetPosition=baitPosition;
                currentProperties.Color=accessory.Data.DefaultSafeColor;
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Fan,currentProperties);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_消灭之脚指路3_第{currentRound}轮";
                currentProperties.Scale=new(2);
                currentProperties.Position=baitPosition;
                currentProperties.TargetPosition=myPosition;
                currentProperties.ScaleMode|=ScaleMode.YByDistance;
                currentProperties.Color=UnifiedGuidanceColor;
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
                
                phase2sub2_allThingsEndingSemaphore.WaitOne(6375+COMMON_INTERVAL);
                
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路1_第{currentRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路2_第{currentRound}轮");
                accessory.Method.RemoveDraw($"P2_遗弃末世_消灭之脚指路3_第{currentRound}轮");

            }
            
            if(currentRound%2==0&&phase2sub2_spellwaveAuxiliaryLines) {

                Vector3 fanPosition1=PHASE2_SUB2_EVEN_LEFT_FAN;
                Vector3 fanPosition2=PHASE2_SUB2_EVEN_RIGHT_FAN;
                
                fanPosition1=rotatePosition(fanPosition1,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[currentRound]);
                fanPosition2=rotatePosition(fanPosition2,ARENA_CENTER,Math.PI/4*phase2sub2_discretizedTowerGap[currentRound]);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_指路辅助线1_第{currentRound}轮";
                currentProperties.Scale=new(0.5f);
                currentProperties.Position=fanPosition1;
                currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();

                currentProperties.Name=$"P2_遗弃末世_指路辅助线2_第{currentRound}轮";
                currentProperties.Scale=new(0.5f);
                currentProperties.Position=fanPosition2;
                currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
                currentProperties.DestoryAt=MAXIMUM_DURATION;
            
                accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);

            }
            
            currentProperties=accessory.Data.GetDefaultDrawProperties();    

            currentProperties.Name=$"P2_遗弃末世_指路_第{currentRound}轮";
            currentProperties.Scale=new(2);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.TargetPosition=myPosition;
            currentProperties.ScaleMode|=ScaleMode.YByDistance;
            currentProperties.Color=UnifiedGuidanceColor;
            currentProperties.DestoryAt=MAXIMUM_DURATION;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
            
        }

    [ScriptMethod(name:"P2 遗弃末世 消灭之脚 数据收集",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47836|47837)$"],
            userControl:false)]

        public void P2_遗弃末世_消灭之脚_数据收集(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }

            lock(PHASE2_SUB2_ALL_THINGS_ENDING_COUNTER_LOCK) {

                Interlocked.Increment(ref phase2sub2_allThingsEndingCounter);

                if(phase2sub2_allThingsEndingCounter%4==0) {

                    phase2sub2_allThingsEndingSemaphore.Set();
                    
                    if(enableDebugLogging) {

                        accessory.Log.Debug($"""
                                             phase2sub2_allThingsEndingCounter={phase2sub2_allThingsEndingCounter}
                                             All Things Ending semaphore has been signalled.
                                             """);

                    }

                }

            }

        }

    private DrawModeEnum getDrawModeEnum(DrawTypeEnum currentType) {

            switch(phase2sub2_drawingType) {
                
                case Phase2Sub2_DrawingTypes.默认: {

                    return DrawModeEnum.Default;

                }

                case Phase2Sub2_DrawingTypes.全VFX: {

                    return DrawModeEnum.Vfx;

                }
                
                case Phase2Sub2_DrawingTypes.作者推荐_圆形ImGui_其余VFX: {

                    if(currentType==DrawTypeEnum.Circle) {

                        return DrawModeEnum.Imgui;

                    }

                    else {

                        return DrawModeEnum.Vfx;

                    }

                }
                
                case Phase2Sub2_DrawingTypes.全ImGui: {

                    return DrawModeEnum.Imgui;

                }

                default: {

                    return DrawModeEnum.Default;

                }
                
            }
            
        }

    [ScriptMethod(name:"P2 遗弃末世 咏唱危机 (范围)",
            eventType:EventTypeEnum.EnvControl,
            eventCondition:["Flag:8"])]

        public void P2_遗弃末世_咏唱危机_范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertStringToSignedInteger(@event["Index"], out var index)) {
                
                return;
                
            }

            if(index<1||index>8) {

                return;

            }
            
            int drawingDuration=((int)(phase2sub2_drawingDuration*1000));

            if(drawingDuration<=0) {

                return;

            }
            
            int delay=0;
            int duration=0;

            if(drawingDuration>7000) {

                delay=125;
                duration=7000;

            }

            else {

                delay=7125-drawingDuration;
                duration=drawingDuration;

            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            for(int i=0;i<8;++i) {
                
                if(phase2sub2_iconType[i]==Phase2Sub2_IconTypes.UNKNOWN) {
                    
                    continue;
                    
                }
                
                switch(phase2sub2_iconType[i]) {

                    case Phase2Sub2_IconTypes.FAN: {
                                    
                        currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                        currentProperties.Scale=new(40);
                        currentProperties.Radian=float.Pi/2;
                        currentProperties.Owner=accessory.Data.PartyList[i];
                        currentProperties.TargetResolvePattern=PositionResolvePatternEnum.PlayerNearestOrder;
                        currentProperties.TargetOrderIndex=1;
                        currentProperties.FadeCentrePosition=rotatePosition(PHASE2_SUB2_RAW_TOWER_POSITION,ARENA_CENTER,Math.PI/4*(index-1));
                        currentProperties.FadeDistance=PHASE2_SUB2_TOWER_RADIUS;
                        currentProperties.FadeMode=FadeMode.OmenCentre;
                        currentProperties.Color=accessory.Data.DefaultDangerColor;
                        currentProperties.Delay=delay;
                        currentProperties.DestoryAt=duration;

                        accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Fan),DrawTypeEnum.Fan,currentProperties);

                        break;
                                        
                    }
                                
                    case Phase2Sub2_IconTypes.SPREAD: {

                        if(phase2sub2_spellwaveOnly) {

                            break;

                        }
                                    
                        currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                        currentProperties.Scale=new(5);
                        currentProperties.Owner=accessory.Data.PartyList[i];
                        currentProperties.FadeCentrePosition=rotatePosition(PHASE2_SUB2_RAW_TOWER_POSITION,ARENA_CENTER,Math.PI/4*(index-1));
                        currentProperties.FadeDistance=PHASE2_SUB2_TOWER_RADIUS;
                        currentProperties.FadeMode=FadeMode.OmenCentre;
                        currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
                        currentProperties.Delay=delay;
                        currentProperties.DestoryAt=duration;

                        accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);

                        break;

                    }
                                
                    case Phase2Sub2_IconTypes.STACK: {
                        
                        if(phase2sub2_spellwaveOnly) {

                            break;

                        }
                                    
                        currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                        currentProperties.Scale=new(5);
                        currentProperties.Owner=accessory.Data.PartyList[i];
                        currentProperties.FadeCentrePosition=rotatePosition(PHASE2_SUB2_RAW_TOWER_POSITION,ARENA_CENTER,Math.PI/4*(index-1));
                        currentProperties.FadeDistance=PHASE2_SUB2_TOWER_RADIUS;
                        currentProperties.FadeMode=FadeMode.OmenCentre;
                        currentProperties.Color=colourOfDirectionIndicators.V4.WithW(1);
                        currentProperties.Delay=delay;
                        currentProperties.DestoryAt=duration;

                        accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);

                        break;

                    }

                    case Phase2Sub2_IconTypes.UNKNOWN: {

                        break;
                                
                    }
                            
                    default: {

                        break;

                    }
                            
                }
                    
            }
            
        }

    [ScriptMethod(name:"P2 遗弃末世 (塔辅助线)",
            eventType:EventTypeEnum.EnvControl,
            eventCondition:["Flag:2"])]

        public void P2_遗弃末世_塔辅助线(Event @event,ScriptAccessory accessory) {

            if(!phase2sub2_towerAuxiliaryLines) {

                return;

            }
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertStringToSignedInteger(@event["Index"], out var index)) {
                
                return;
                
            }

            if(index<1||index>8) {

                return;

            }
            
            Vector3 towerCenter=PHASE2_SUB2_RAW_TOWER_POSITION;
            Vector3 relativeNorth=new Vector3(PHASE2_SUB2_RAW_TOWER_POSITION.X,PHASE2_SUB2_RAW_TOWER_POSITION.Y,PHASE2_SUB2_RAW_TOWER_POSITION.Z+1);
            Vector3 relativeWest=new Vector3(PHASE2_SUB2_RAW_TOWER_POSITION.X+1,PHASE2_SUB2_RAW_TOWER_POSITION.Y,PHASE2_SUB2_RAW_TOWER_POSITION.Z);
            
            towerCenter=rotatePosition(towerCenter,ARENA_CENTER,Math.PI/4*(index-1));
            relativeNorth=rotatePosition(relativeNorth,ARENA_CENTER,Math.PI/4*(index-1));
            relativeWest=rotatePosition(relativeWest,ARENA_CENTER,Math.PI/4*(index-1));
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Scale=new(0.125f,8);
            currentProperties.Position=towerCenter;
            currentProperties.TargetPosition=relativeNorth;
            currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
            currentProperties.DestoryAt=10000;
        
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Straight,currentProperties);
            
            currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Scale=new(0.125f,8);
            currentProperties.Position=towerCenter;
            currentProperties.TargetPosition=relativeWest;
            currentProperties.Color=phase2sub2_colourOfAuxiliaryLines.V4.WithW(1);
            currentProperties.DestoryAt=10000;
        
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Straight,currentProperties);
            
        }

    [ScriptMethod(name:"P2 遗弃末世 过去终结与未来终结 (引导范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47826|47827)$"])]

        public void P2_遗弃末世_过去终结与未来终结_引导范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            for(uint i=1;i<=4;++i) {
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                currentProperties.Scale=new(5);
                currentProperties.Owner=sourceId;
                currentProperties.CentreResolvePattern=PositionResolvePatternEnum.PlayerNearestOrder;
                currentProperties.CentreOrderIndex=i;
                currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
                currentProperties.DestoryAt=6750;

                accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Circle),DrawTypeEnum.Circle,currentProperties);
                
            }

        }

    [ScriptMethod(name:"P2 遗弃末世 过去终结与未来终结 (数据收集)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47826|47827)$"],
            userControl:false)]

        public void P2_遗弃末世_过去终结与未来终结_数据收集(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(string.Equals(@event["ActionId"],"47826")) {

                isFuturesEnd=true;

            }
            
            if(string.Equals(@event["ActionId"],"47827")) {

                isFuturesEnd=false;

            }
            
            if(enableDebugLogging) {

                accessory.Log.Debug($"""
                                     isFuturesEnd={isFuturesEnd}
                                     """);

            }

        }

    [ScriptMethod(name:"P2 遗弃末世 消灭之脚 (引导范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47826|47827)$"])]

        public void P2_遗弃末世_消灭之脚_引导范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
            currentProperties.Scale=new(100);
            currentProperties.Radian=float.Pi;
            currentProperties.Owner=sourceId;
            currentProperties.TargetObject=accessory.Data.Me;
            currentProperties.Color=accessory.Data.DefaultDangerColor;
            currentProperties.Delay=6750;
            currentProperties.DestoryAt=6500;

            if(string.Equals(@event["ActionId"],"47826")) {

                currentProperties.Rotation=0;

            }
            
            if(string.Equals(@event["ActionId"],"47827")) {

                currentProperties.Rotation=float.Pi;

            }

            accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Fan),DrawTypeEnum.Fan,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世 消灭之脚 (范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47836|47837)$"])]

        public void P2_遗弃末世_消灭之脚_范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
            currentProperties.Scale=new(100);
            currentProperties.Radian=float.Pi;
            currentProperties.Owner=sourceId;
            currentProperties.Color=accessory.Data.DefaultDangerColor;
            currentProperties.DestoryAt=5000;
            
            if(string.Equals(@event["ActionId"],"47836")) {

                currentProperties.Rotation=0;

            }
            
            if(string.Equals(@event["ActionId"],"47837")) {

                currentProperties.Rotation=float.Pi;

            }

            accessory.Method.SendDraw(getDrawModeEnum(DrawTypeEnum.Fan),DrawTypeEnum.Fan,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世后 制裁之光 (阶段控制)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:47805"],
            userControl:false)]

        public void P2_遗弃末世后_制裁之光_阶段控制(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }

            phase=3;
            
            if(enableDebugLogging) {
                
                accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
                
            }

        }

    [ScriptMethod(name:"P2 遗弃末世后 破坏之翼 (单翼范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:regex:^(47821|47822)$"])]

        public void P2_遗弃末世后_破坏之翼_单翼范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=3&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
            currentProperties.Scale=new(40,80);
            currentProperties.Owner=sourceId;
            currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
            currentProperties.DestoryAt=4000;
            
            if(string.Equals(@event["ActionId"],"47821")) {

                currentProperties.Rotation=float.Pi/2;

            }
            
            if(string.Equals(@event["ActionId"],"47822")) {

                currentProperties.Rotation=-float.Pi/2;

            }

            accessory.Method.SendDraw(DrawModeEnum.Default,DrawTypeEnum.Rect,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世后 破坏之翼 (双翼范围)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:50311"])]

        public void P2_遗弃末世后_破坏之翼_双翼范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=3&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
            currentProperties.Scale=new(7);
            currentProperties.Owner=sourceId;
            currentProperties.CentreResolvePattern=PositionResolvePatternEnum.PlayerNearestOrder;
            currentProperties.CentreOrderIndex=1;
            currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
            currentProperties.DestoryAt=4000;

            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Circle,currentProperties);
            
            currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
            currentProperties.Scale=new(7);
            currentProperties.Owner=sourceId;
            currentProperties.CentreResolvePattern=PositionResolvePatternEnum.PlayerFarestOrder;
            currentProperties.CentreOrderIndex=1;
            currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
            currentProperties.DestoryAt=4000;

            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Circle,currentProperties);

        }

    [ScriptMethod(name:"P2 遗弃末世后 异三角 (数据收集与范围)",
            eventType:EventTypeEnum.ObjectChanged,
            eventCondition:["DataId:regex:^(2015154|2015155)$"])]

        public void P2_遗弃末世后_异三角_数据收集与范围(Event @event,ScriptAccessory accessory) {
            
            if(majorPhase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=3&&!skipPhaseChecks) {

                return;

            }
            
            if(!string.Equals(@event["Operate"],"Add")) {

                return;

            }

            if(phase2sub3_trineCounter>=7) {

                return;

            }
            
            Vector3 sourcePosition=ARENA_CENTER;

            try {

                sourcePosition=JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);

            } catch(Exception e) {
                
                accessory.Log.Error("SourcePosition deserialization failed.");

                return;

            }

            int delay=-1;
            int duration1=-1;
            int duration2=-1;

            lock(PHASE2_SUB3_TRINE_COUNTER_LOCK) {

                Interlocked.Increment(ref phase2sub3_trineCounter);

                if(phase2sub3_trineCounter<=3) {

                    delay=0;
                    duration1=9875;
                    duration2=2000;

                }

                else {

                    delay=7875;
                    duration1=2000;
                    duration2=2000;
                    
                }

            }

            Vector3 position=sourcePosition;
            
            if(string.Equals(@event["DataId"],"2015154")) {

                position=new Vector3(sourcePosition.X-3,sourcePosition.Y,sourcePosition.Z+5);

            }
            
            if(string.Equals(@event["DataId"],"2015155")) {

                position=new Vector3(sourcePosition.X+3,sourcePosition.Y,sourcePosition.Z+5);

            }
            
            if(string.Equals(@event["DataId"],"2015154")
               &&
               Vector3.Distance(sourcePosition,new Vector3(88.45f,0,90))<COMMON_DEVIATION) {

                position=new Vector3(sourcePosition.X+3,sourcePosition.Y,sourcePosition.Z+5); // To be changed in the future.

            }
            
            if(Vector3.Distance(position,sourcePosition)<COMMON_DEVIATION) {

                return;

            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            for(int i=0;i<3;++i) {
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                currentProperties.Scale=new(6);
                currentProperties.Position=rotatePosition(position,sourcePosition,Math.PI/3*2*i);
                currentProperties.Color=accessory.Data.DefaultDangerColor;
                currentProperties.Delay=delay;
                currentProperties.DestoryAt=duration1;

                accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Circle,currentProperties);
                
                currentProperties=accessory.Data.GetDefaultDrawProperties();
                                    
                currentProperties.Scale=new(6);
                currentProperties.Position=rotatePosition(position,sourcePosition,Math.PI/3*2*i);
                currentProperties.Color=colourOfExtremelyDangerousAttacks.V4.WithW(1);
                currentProperties.Delay=delay+duration1;
                currentProperties.DestoryAt=duration2;

                accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Circle,currentProperties);
                
            }

        }

    [ScriptMethod(name: "P3 (阶段控制)", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:3218"], userControl: false)]
    public void P3_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["SourceDataId"], "19504"))
        {
            return;
        }

        if (!preserveDrawingsWhileSwitchingPhase)
        {
            accessory.Method.RemoveDraw(".*");
        }

        StopPreviousPhase(accessory, 3);
        majorPhase = 3;
        phase = 1;
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P3 暴雷 (死刑范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47881"])]
    public void P3_暴雷_死刑范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
        currentProperties.DestoryAt = 8125;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 经度聚爆与纬度聚爆 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47870|47869)$"])]
    public void P3_经度聚爆与纬度聚爆_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (string.Equals(@event["ActionId"], "47869"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: 0, color: accessory.Data.DefaultDangerColor, delay: 0, duration: 5750);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: float.Pi, color: accessory.Data.DefaultDangerColor, delay: 0, duration: 5750);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: float.Pi / 2, color: accessory.Data.DefaultDangerColor, delay: 5750, duration: 2000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: -(float.Pi / 2), color: accessory.Data.DefaultDangerColor, delay: 5750, duration: 2000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
        }

        if (string.Equals(@event["ActionId"], "47870"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: float.Pi / 2, color: accessory.Data.DefaultDangerColor, delay: 0, duration: 5750);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: -(float.Pi / 2), color: accessory.Data.DefaultDangerColor, delay: 0, duration: 5750);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: 0, color: accessory.Data.DefaultDangerColor, delay: 5750, duration: 2000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
            currentProperties = DrawTools.Create(accessory, scale: new(40), radian: float.Pi / 2, owner: sourceId, rotation: float.Pi, color: accessory.Data.DefaultDangerColor, delay: 5750, duration: 2000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 (阶段控制)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47858"], userControl: false)]
    public void P3_深层痛楚_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 1 && !skipPhaseChecks)
        {
            return;
        }

        phase = 2;
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 水晶 (数据收集)", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["DataId:regex:^(2015290|2015291|2015292)$"], userControl: false)]
    public void P3_深层痛楚_水晶_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["Operate"], "Add"))
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        if (string.Equals(@event["DataId"], "2015290"))
        {
            if (Vector3.Distance(phase3sub2_fireCrystalPosition, ARENA_CENTER) > COMMON_DEVIATION)
            {
                return;
            }

            phase3sub2_fireCrystalPosition = sourcePosition;
            phase3sub2_fireCrystalSemaphore.Set();
            if (enableDebugLogging)
            {
                accessory.Log.Debug($"phase3sub2_fireCrystalPosition={phase3sub2_fireCrystalPosition}");
            }
        }

        if (string.Equals(@event["DataId"], "2015291"))
        {
            if (Vector3.Distance(phase3sub2_waterCrystalPosition, ARENA_CENTER) > COMMON_DEVIATION)
            {
                return;
            }

            phase3sub2_waterCrystalPosition = sourcePosition;
            phase3sub2_waterCrystalSemaphore.Set();
            if (enableDebugLogging)
            {
                accessory.Log.Debug($"phase3sub2_waterCrystalPosition={phase3sub2_waterCrystalPosition}");
            }
        }

        if (string.Equals(@event["DataId"], "2015292"))
        {
            if (Vector3.Distance(phase3sub2_windCrystalPosition, ARENA_CENTER) > COMMON_DEVIATION)
            {
                return;
            }

            phase3sub2_windCrystalPosition = sourcePosition;
            if (enableDebugLogging)
            {
                accessory.Log.Debug($"phase3sub2_windCrystalPosition={phase3sub2_windCrystalPosition}");
            }
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 混沌之风与混沌之逆风 (数据收集)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(1602|1603)$"], userControl: false)]
    public void P3_深层痛楚_混沌之风与混沌之逆风_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int targetIndex = accessory.Data.PartyList.IndexOf(((uint)targetId));
        if (!isLegalPartyIndex(targetIndex))
        {
            return;
        }

        lock (phase3sub2_shouldFaceBoss)
        {
            if (string.Equals(@event["StatusID"], "1602"))
            {
                phase3sub2_shouldFaceBoss[targetIndex] = false;
            }

            if (string.Equals(@event["StatusID"], "1603"))
            {
                phase3sub2_shouldFaceBoss[targetIndex] = true;
            }
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 暴雷 (钢铁范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47890"])]
    public void P3_深层痛楚_暴雷_钢铁范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(14.8f), owner: sourceId, color: accessory.Data.DefaultDangerColor, duration: 7000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 混沌之炎 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:1600"])]
    public void P3_深层痛楚_混沌之炎_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 0;
        if (durationMilliseconds <= 32500)
        {
            standardDuration = 6750;
        }
        else
        {
            standardDuration = 4000;
        }

        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_混沌之炎_范围_{targetId}", scale: new(5), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 烈焰 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:1600", "SourceId:E0000000"], suppress: COMMON_INTERVAL)]
    public void P3_深层痛楚_烈焰_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 0;
        if (durationMilliseconds <= 32500)
        {
            standardDuration = 6750;
        }
        else
        {
            standardDuration = 4000;
        }

        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        bool signalled = ScriptRuntime.Wait(accessory, phase3sub2_fireCrystalSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_烈焰_范围_2", scale: new(10), innerScale: new(5), radian: float.Pi * 2, position: phase3sub2_fireCrystalPosition);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        currentProperties.CentreOrderIndex = 2;
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.Delay = delay;
        currentProperties.DestoryAt = duration + 2875;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Donut, currentProperties);
        currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_烈焰_范围_1", scale: new(10), innerScale: new(5), radian: float.Pi * 2, position: phase3sub2_fireCrystalPosition);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.Delay = delay;
        currentProperties.DestoryAt = duration + 2875;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Donut, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 混沌之炎与烈焰 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:1600"], userControl: false)]
    public void P3_深层痛楚_混沌之炎与烈焰_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P3_深层痛楚_混沌之炎_范围_{targetId}");
        lock (phase3sub2_fireCrystalSemaphore)
        {
            if (phase3sub2_infernoCounter >= 1)
            {
                accessory.Method.RemoveDraw($"P3_深层痛楚_烈焰_范围_{phase3sub2_infernoCounter}");
                --phase3sub2_infernoCounter;
            }
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 混沌之水 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:1601"])]
    public void P3_深层痛楚_混沌之水_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 0;
        if (durationMilliseconds <= 32500)
        {
            standardDuration = 6750;
        }
        else
        {
            standardDuration = 4000;
        }

        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_混沌之水_范围_{targetId}", scale: new(10), innerScale: new(5), radian: float.Pi * 2, owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Donut, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 海啸 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:1601", "SourceId:E0000000"], suppress: COMMON_INTERVAL)]
    public void P3_深层痛楚_海啸_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 0;
        if (durationMilliseconds <= 32500)
        {
            standardDuration = 6750;
        }
        else
        {
            standardDuration = 4000;
        }

        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        bool signalled = ScriptRuntime.Wait(accessory, phase3sub2_waterCrystalSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_海啸_范围_2", scale: new(5), position: phase3sub2_waterCrystalPosition);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        currentProperties.CentreOrderIndex = 2;
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.Delay = delay;
        currentProperties.DestoryAt = duration + 2875;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
        currentProperties = DrawTools.Create(accessory, name: $"P3_深层痛楚_海啸_范围_1", scale: new(5), position: phase3sub2_waterCrystalPosition);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.Delay = delay;
        currentProperties.DestoryAt = duration + 2875;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 混沌之水与海啸 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:1601"], userControl: false)]
    public void P3_深层痛楚_混沌之水与海啸_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P3_深层痛楚_混沌之水_范围_{targetId}");
        lock (phase3sub2_waterCrystalSemaphore)
        {
            if (phase3sub2_tsunamiCounter >= 1)
            {
                accessory.Method.RemoveDraw($"P3_深层痛楚_海啸_范围_{phase3sub2_tsunamiCounter}");
                --phase3sub2_tsunamiCounter;
            }
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 本影爆碎 (引导指示)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47870|47869)$"])]
    public void P3_深层痛楚_本影爆碎_引导指示(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, name: "P3_深层痛楚_本影爆碎_引导指示1", scale: new(2), owner: sourceId);
        currentProperties.TargetResolvePattern = PositionResolvePatternEnum.PlayerFarestOrder;
        currentProperties.TargetOrderIndex = 1;
        currentProperties.ScaleMode |= ScaleMode.YByDistance;
        currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
        currentProperties.Delay = 9875;
        currentProperties.DestoryAt = MAXIMUM_DURATION;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
        currentProperties = DrawTools.Create(accessory, name: "P3_深层痛楚_本影爆碎_引导指示2", scale: new(20), owner: sourceId);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerFarestOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
        currentProperties.Delay = 9875;
        currentProperties.DestoryAt = MAXIMUM_DURATION;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 本影爆碎 (引导指示清除)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47872"], userControl: false)]
    public void P3_深层痛楚_本影爆碎_引导指示清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        accessory.Method.RemoveDraw("P3_深层痛楚_本影爆碎_引导指示1");
        accessory.Method.RemoveDraw("P3_深层痛楚_本影爆碎_引导指示2");
    }

    [ScriptMethod(name: "P3 深层痛楚 本影爆碎 (落点指示)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47872"])]
    public void P3_深层痛楚_本影爆碎_落点指示(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        Vector3 effectPosition = ARENA_CENTER;
        try
        {
            effectPosition = JsonConvert.DeserializeObject<Vector3>(@event["EffectPosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("EffectPosition deserialization failed.");
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(2), owner: sourceId, targetPosition: effectPosition);
        currentProperties.ScaleMode |= ScaleMode.YByDistance;
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.DestoryAt = 5000;
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
        currentProperties = DrawTools.Create(accessory, scale: new(20), position: effectPosition, color: accessory.Data.DefaultDangerColor, duration: 5000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 真空波 (面向指示,仅坦克LB解法)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47891"])]
    public void P3_深层痛楚_真空波_面向指示_仅坦克LB解法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!phase3sub2_tankLimitBreakStrat)
        {
            return;
        }

        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        int myIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
        if (!isLegalPartyIndex(myIndex))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(1, 3), owner: accessory.Data.Me, targetObject: sourceId, color: accessory.Data.DefaultSafeColor, delay: 4750, duration: 4250);
        if (phase3sub2_shouldFaceBoss[myIndex])
        {
            currentProperties.Rotation = 0;
        }
        else
        {
            currentProperties.Rotation = float.Pi;
        }

        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, currentProperties);
    }

    /*
        
        [ScriptMethod(name:"P3 深层痛楚 真空波 (正确处理时的击退指示,仅坦克LB解法)",
            eventType:EventTypeEnum.StartCasting,
            eventCondition:["ActionId:47891"])]

        public void P3_深层痛楚_真空波_正确处理时的击退指示_仅坦克LB解法(Event @event,ScriptAccessory accessory) {
            
            if(!phase3sub2_tankLimitBreakStrat) {

                return;

            }
            
            if(majorPhase!=3&&!skipPhaseChecks) {

                return;

            }
            
            if(phase!=2&&!skipPhaseChecks) {

                return;

            }
            
            if(!convertObjectIdToDecimal(@event["SourceId"],out var sourceId)) {
                
                return;
                
            }
            
            var currentProperties=accessory.Data.GetDefaultDrawProperties();

            currentProperties.Scale=new(2,10);
            currentProperties.Owner=accessory.Data.Me;
            currentProperties.TargetObject=sourceId;
            currentProperties.Rotation=float.Pi;
            currentProperties.Color=colourOfDirectionIndicators.V4.WithW(1);
            currentProperties.Delay=5000;
            currentProperties.DestoryAt=4000;
            
            accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Arrow,currentProperties);

        }
        
        */
    [ScriptMethod(name: "P3 深层痛楚 龙卷风 (范围,仅坦克LB解法)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47891"])]
    public void P3_深层痛楚_龙卷风_范围_仅坦克LB解法(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (!phase3sub2_tankLimitBreakStrat)
        {
            return;
        }

        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        for (uint i = 1; i <= 8; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6), position: phase3sub2_windCrystalPosition);
            currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
            currentProperties.CentreOrderIndex = i;
            currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
            currentProperties.Delay = 9000;
            currentProperties.DestoryAt = 2875;
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
    }

    [ScriptMethod(name: "P3 深层痛楚 究极冲击波 (数据收集)", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47843"])]
    public void P3_深层痛楚_究极冲击波_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["TargetIndex"], "1"))
        {
            return;
        }

        if (phase3sub2_ultimaBlasterCounter >= 8)
        {
            return;
        }

        Vector3 sourcePosition = ARENA_CENTER;
        try
        {
            sourcePosition = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("SourcePosition deserialization failed.");
            return;
        }

        int discretizedPosition = discretizePosition(sourcePosition, ARENA_CENTER, 8);
        lock (PHASE3_SUB2_ULTIMA_BLASTER_COUNTER_LOCK)
        {
            Interlocked.Increment(ref phase3sub2_ultimaBlasterCounter);
            if (phase3sub2_ultimaBlasterCounter == 1)
            {
                phase3sub2_firstUltimaBlasterPosition = discretizedPosition;
            }

            if (phase3sub2_ultimaBlasterCounter == 2)
            {
                if ((discretizedPosition - 1 + 8) % 8 == phase3sub2_firstUltimaBlasterPosition)
                {
                    phase3sub2_baitClockwise = false;
                }

                if ((discretizedPosition + 1 + 8) % 8 == phase3sub2_firstUltimaBlasterPosition)
                {
                    phase3sub2_baitClockwise = true;
                }

                if (enableDebugLogging)
                {
                    accessory.Log.Debug($"phase3sub2_firstUltimaBlasterPosition={phase3sub2_firstUltimaBlasterPosition}\nphase3sub2_baitClockwise={phase3sub2_baitClockwise}");
                }
            }
        }
    }

    private int getTargetIconNumber(string id)
    {
        if (string.Equals(id, "0150"))
        {
            return 1;
        }

        if (string.Equals(id, "0151"))
        {
            return 2;
        }

        if (string.Equals(id, "0152"))
        {
            return 3;
        }

        if (string.Equals(id, "0153"))
        {
            return 4;
        }

        if (string.Equals(id, "01B5"))
        {
            return 5;
        }

        if (string.Equals(id, "01B6"))
        {
            return 6;
        }

        if (string.Equals(id, "01B7"))
        {
            return 7;
        }

        if (string.Equals(id, "01B8"))
        {
            return 8;
        }

        return -1;
    }

    [ScriptMethod(name: "P3 深层痛楚 究极冲击波 (范围)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(0150|0151|0152|0153|01B5|01B6|01B7|01B8)$"])]
    public void P3_深层痛楚_究极冲击波_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int targetIconNumber = getTargetIconNumber(@event["Id"]);
        if (!isLegalPartyIndex(targetIconNumber - 1))
        {
            return;
        }

        int discretizedPosition = -1;
        if (phase3sub2_baitClockwise)
        {
            discretizedPosition = (phase3sub2_firstUltimaBlasterPosition + (targetIconNumber - 1) + 16) % 8;
        }
        else
        {
            discretizedPosition = (phase3sub2_firstUltimaBlasterPosition - (targetIconNumber - 1) + 16) % 8;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(6, 100), position: rotatePosition(new Vector3(100, 0, 80), ARENA_CENTER, Math.PI / 4 * discretizedPosition), targetObject: targetId, color: accessory.Data.DefaultDangerColor, delay: 1125, duration: 11000 + 250 * (targetIconNumber - 1));
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
    }

    [ScriptMethod(name: "P3 深层痛楚 究极冲击波 (指路)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:regex:^(0150|0151|0152|0153|01B5|01B6|01B7|01B8)$"])]
    public void P3_深层痛楚_究极冲击波_指路(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        if (targetId != accessory.Data.Me)
        {
            return;
        }

        int targetIconNumber = getTargetIconNumber(@event["Id"]);
        if (!isLegalPartyIndex(targetIconNumber - 1))
        {
            return;
        }

        int discretizedPosition = -1;
        if (phase3sub2_baitClockwise)
        {
            discretizedPosition = (phase3sub2_firstUltimaBlasterPosition + (targetIconNumber - 1) + 16) % 8;
        }
        else
        {
            discretizedPosition = (phase3sub2_firstUltimaBlasterPosition - (targetIconNumber - 1) + 16) % 8;
        }

        discretizedPosition = (discretizedPosition + 4 + 16) % 8;
        Vector3 myPosition = rotatePosition(new Vector3(100, 0, 81), ARENA_CENTER, Math.PI / 4 * discretizedPosition);
        switch (phase3sub2_ultimaBlasterStrat)
        {
            case Phase3Sub2_UltimaBlasterStrats.与预兆的顺逆相反:
            {
                if (phase3sub2_baitClockwise)
                {
                    myPosition = rotatePosition(myPosition, ARENA_CENTER, Math.PI / 8);
                }
                else
                {
                    myPosition = rotatePosition(myPosition, ARENA_CENTER, -(Math.PI / 8));
                }

                break;
            }

            case Phase3Sub2_UltimaBlasterStrats.固定顺时针:
            {
                myPosition = rotatePosition(myPosition, ARENA_CENTER, Math.PI / 8);
                break;
            }

            case Phase3Sub2_UltimaBlasterStrats.固定逆时针:
            {
                myPosition = rotatePosition(myPosition, ARENA_CENTER, -(Math.PI / 8));
                break;
            }

            default:
            {
                break;
            }
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(2), owner: accessory.Data.Me, targetPosition: myPosition);
        currentProperties.ScaleMode |= ScaleMode.YByDistance;
        currentProperties.Color = accessory.Data.DefaultSafeColor;
        currentProperties.Delay = 1125;
        currentProperties.DestoryAt = 11000 + 250 * (targetIconNumber - 1);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, currentProperties);
    }

    [ScriptMethod(name: "P3 地震 (阶段控制)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50546"], userControl: false)]
    public void P3_地震_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 2 && !skipPhaseChecks)
        {
            return;
        }

        phase = 3;
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P3 地震 响亮亮耳光 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47846|47847)$"])]
    public void P3_地震_响亮亮耳光_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        int xOffset = 0;
        if (string.Equals(@event["ActionId"], "47846"))
        {
            xOffset = 10;
        }

        if (string.Equals(@event["ActionId"], "47847"))
        {
            xOffset = -10;
        }

        if (xOffset == 0)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(13), owner: sourceId);
        currentProperties.Offset = new Vector3(xOffset, 0, 10);
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.DestoryAt = 5750;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        currentProperties = DrawTools.Create(accessory, scale: new(13), owner: sourceId);
        currentProperties.Offset = new Vector3(xOffset, 0, 0);
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.DestoryAt = 6375;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        currentProperties = DrawTools.Create(accessory, scale: new(13), owner: sourceId);
        currentProperties.Offset = new Vector3(xOffset, 0, -10);
        currentProperties.Color = accessory.Data.DefaultDangerColor;
        currentProperties.DestoryAt = 6875;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        currentProperties = DrawTools.Create(accessory, scale: new(6), position: ARENA_CENTER, color: accessory.Data.DefaultDangerColor, delay: 5125, duration: 3250);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
        if (string.Equals(@event["ActionId"], "47846"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(100), radian: float.Pi / 3, position: ARENA_CENTER, targetObject: accessory.Data.Me, color: colourOfDirectionIndicators.V4.WithW(1), delay: 5125, duration: 3375);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
        }

        if (string.Equals(@event["ActionId"], "47847"))
        {
            int myIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
            if (!isLegalPartyIndex(myIndex))
            {
                return;
            }

            for (int i = 0; i < 8; ++i)
            {
                int currentIndex = accessory.Data.PartyList.IndexOf(accessory.Data.PartyList[i]);
                if (!isLegalPartyIndex(currentIndex))
                {
                    continue;
                }
                else
                {
                    if (isTank(currentIndex) == isTank(myIndex) && isHealer(currentIndex) == isHealer(myIndex) && isDps(currentIndex) == isDps(myIndex))
                    {
                        currentProperties = DrawTools.Create(accessory, scale: new(100), radian: float.Pi / 3, position: ARENA_CENTER, targetObject: accessory.Data.PartyList[i], color: colourOfDirectionIndicators.V4.WithW(1), delay: 5125, duration: 3375);
                        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, currentProperties);
                    }
                    else
                    {
                        continue;
                    }
                }
            }
        }
    }

    [ScriptMethod(name: "P3 地震 黑洞 (碰撞箱范围)", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"])]
    public void P3_地震_黑洞_碰撞箱范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P3_地震_黑洞_碰撞箱范围_{sourceId}", scale: new(2), owner: sourceId, color: colourOfExtremelyDangerousAttacks.V4.WithW(1), duration: MAXIMUM_DURATION);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P3 地震 黑洞 (碰撞箱范围清除)", eventType: EventTypeEnum.RemoveCombatant, eventCondition: ["DataId:19512"], userControl: false)]
    public void P3_地震_黑洞_碰撞箱范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P3_地震_黑洞_碰撞箱范围_{sourceId}");
    }

    [ScriptMethod(name: "P3 地震 黑洞 (连线范围)", eventType: EventTypeEnum.VfxEvent, eventCondition: ["Id:84"])]
    public void P3_地震_黑洞_连线范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["Type"], "Channeling"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        lock (phase3sub3_blackHoleDrawingCounter)
        {
            int lastDrawing = phase3sub3_blackHoleDrawingCounter.GetOrAdd(sourceId, 0);
            accessory.Method.RemoveDraw($"P3_地震_黑洞_连线范围_{sourceId}_{lastDrawing}");
            Interlocked.Increment(ref lastDrawing);
            phase3sub3_blackHoleDrawingCounter[sourceId] = lastDrawing;
            var currentProperties = DrawTools.Create(accessory, name: $"P3_地震_黑洞_连线范围_{sourceId}_{lastDrawing}", scale: new(6, 125), owner: sourceId, targetObject: targetId, color: accessory.Data.DefaultDangerColor, duration: MAXIMUM_DURATION);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
        }
    }

    [ScriptMethod(name: "P3 地震 黑洞 (连线范围清除1)", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47868"], userControl: false)]
    public void P3_地震_黑洞_连线范围清除1(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["TargetIndex"], "1"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        lock (phase3sub3_blackHoleDrawingCounter)
        {
            Interlocked.Increment(ref phase3sub3_nothingnessCounter);
            if (!(new List<int>
            {
                4,
                5,
                6,
                7,
                8,
                9,
                13,
                14,
                15,
                16,
                17,
                18
            }.Contains(phase3sub3_nothingnessCounter)))
            {
                accessory.Method.RemoveDraw(@$"^P3_地震_黑洞_连线范围_{sourceId}_.*$");
                phase3sub3_blackHoleDrawingCounter.TryRemove(sourceId, out _);
            }
        }
    }

    [ScriptMethod(name: "P3 地震 黑洞 (连线范围清除2)", eventType: EventTypeEnum.RemoveCombatant, eventCondition: ["DataId:19512"], userControl: false)]
    public void P3_地震_黑洞_连线范围清除2(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        lock (phase3sub3_blackHoleDrawingCounter)
        {
            accessory.Method.RemoveDraw(@$"^P3_地震_黑洞_连线范围_{sourceId}_.*$");
            phase3sub3_blackHoleDrawingCounter.TryRemove(sourceId, out _);
        }
    }

    [ScriptMethod(name: "P3 地震 诅咒敕令 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47873"])]
    public void P3_地震_诅咒敕令_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(80, 60), owner: sourceId, color: accessory.Data.DefaultDangerColor, duration: 5000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
    }

    [ScriptMethod(name: "P3 地震 本色出演的我 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47854"])]
    public void P3_地震_本色出演的我_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(16, 100), owner: sourceId, color: accessory.Data.DefaultDangerColor, duration: 5000);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Straight, currentProperties);
    }

    [ScriptMethod(name: "P3 地震 轰击 (范围)", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:00A1"])]
    public void P3_地震_轰击_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (targetId == accessory.Data.Me)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6), owner: targetId, color: accessory.Data.DefaultSafeColor, duration: 5125);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
        else
        {
            int targetIndex = accessory.Data.PartyList.IndexOf(((uint)targetId));
            if (!isLegalPartyIndex(targetIndex))
            {
                return;
            }

            int myIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
            if (!isLegalPartyIndex(myIndex))
            {
                return;
            }

            if (isSupporter(targetIndex) == isSupporter(myIndex) && isDps(targetIndex) == isDps(myIndex))
            {
                currentProperties = DrawTools.Create(accessory, scale: new(6), owner: targetId, color: accessory.Data.DefaultSafeColor, duration: 5125);
                DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
            /*
                
                    currentProperties=accessory.Data.GetDefaultDrawProperties();
            
                    currentProperties.Scale=new(2);
                    currentProperties.Owner=accessory.Data.Me;
                    currentProperties.TargetObject=targetId;
                    currentProperties.ScaleMode|=ScaleMode.YByDistance;
                    currentProperties.Color=accessory.Data.DefaultSafeColor;
                    currentProperties.DestoryAt=5125;
            
                    accessory.Method.SendDraw(DrawModeEnum.Imgui,DrawTypeEnum.Displacement,currentProperties);
                    
                    // The guidance part has been removed to prevent confusion.
                    
                    */
            }
            else
            {
                currentProperties = DrawTools.Create(accessory, scale: new(6), owner: targetId, color: accessory.Data.DefaultDangerColor, duration: 5125);
                DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
            }
        }
    }

    [ScriptMethod(name: "P3 地震 轰击 (数据收集)", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47875"], userControl: false)]
    public void P3_地震_轰击_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["TargetIndex"], "1"))
        {
            return;
        }

        if (phase3sub3_stackPositions.Count >= 2)
        {
            return;
        }

        Vector3 targetPosition = ARENA_CENTER;
        try
        {
            targetPosition = JsonConvert.DeserializeObject<Vector3>(@event["TargetPosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("TargetPosition deserialization failed.");
            return;
        }

        lock (phase3sub3_stackPositions)
        {
            phase3sub3_stackPositions.Add(targetPosition);
            if (phase3sub3_stackPositions.Count == 2)
            {
                phase3sub3_bigBangSemaphore.Set();
                if (enableDebugLogging)
                {
                    accessory.Log.Debug($"""
                                             phase3sub3_stackPositions:{string.Join(",", phase3sub3_stackPositions)}
                                             """);
                }
            }
        }
    }

    [ScriptMethod(name: "P3 地震 顶起 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47877"])]
    public void P3_地震_顶起_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (phase != 3 && !skipPhaseChecks)
        {
            return;
        }

        bool signalled = ScriptRuntime.Wait(accessory, phase3sub3_bigBangSemaphore, COMMON_INTERVAL);
        if (!signalled)
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        for (int i = 0; i < 2; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6), position: phase3sub3_stackPositions[i], color: accessory.Data.DefaultDangerColor, duration: 4500);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
    }

#region P3 指路与特殊绘制
    const string P3Guide_NoteStr = $"""
        {P3Guide_Version}
        二运黑洞
        - 含指路与指挥模式，需在用户设置开启，副本内使用 `/e kdyhd` 可测试标点优先级。
        - * 黑洞指路依赖标点，黑洞出现前需完成整个标点流程。
        - 共有五种固定优先级配置，其中：
        - * HDT("43765812")：采用 H2 > H1 > D3 > D2 > D1 > D4 > MT > ST
        - * HDT三麻取反("437658120")：排序沿用 HDT，反转最后两个禁止标
        - * THD("12345678")：采用 MT > ST > H1 > H2 > D1 > D2 > D3 > D4
        - * TDN("12567834")：采用 MT > ST > D1 > D2 > D3 > D4 > H1 > H2
        - * 美式T2泥3("56781234")：采用 D1 > D2 > D3 > D4 > MT > ST > H1 > H2

        二运黑洞指挥策略 - 美式T2泥3
        - 根据职能与 Buff 固定标点，其本质为 DTH，但固定T摇2。
        - 无Buff D：攻/锁/禁1；无Buff T/H：攻/锁/禁2；泥土 H/D：攻/锁3
        - 可避免T摇攻1禁1满地乱爬、摇攻3卡奥斯离开场中读半场刀、摇锁3白洞前清血的毒点。

        特殊方法
        - 屏蔽艾克斯迪司释放钢铁暴雷时的连线
        - 巨大凯夫卡释放上桌技能时透明化
        - 治疗与输出职业在决战 Buff 期间，无法选中不能造成伤害的 Boss
        """;
    const string P3Guide_UpdateInfo = $"""
        {P3Guide_Version}
        1. 增加黑洞指示线颜色控制。
        """;
    private const string P3Guide_Name = "绝妖星乱舞_P3";
    private const string P3Guide_Version = "0.0.0.41";
    private const string P3Guide_DebugVersion = "a";
    private int P3Guide__runId = 0;
    public const bool P3Guide_Debugging = false;
    private static readonly List<string> P3Guide_Role = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];
    private static readonly Vector3 P3Guide_Center = new Vector3(100, 0, 100);
    private static readonly Vector3 P3Guide_CrystalBasePos = new Vector3(109.9f, 0, 109.9f);
    private static readonly Vector3 P3Guide_BlackHoleBasePos = new Vector3(100f, 0, 83f);
    private UDMP3Params P3Guide__udmP3Param = new UDMP3Params();
    private PriorityDict P3Guide__pd = new PriorityDict();
    private PriorityDict P3Guide__pdCaptain = new PriorityDict();
    // 夜音一运回退用的原始1600火组身份，避免8秒后状态消失导致分散指路丢失。
    private readonly HashSet<uint> P3Guide__oneFirePlayers = new();


    public enum P3Guide_BoAStgEnum
    {
        // TLB_火炸人群_OverClock,
        TLB_拉火水晶_夜音,
        TLB_纯固定_NoCCHH,
        TLB_相反水晶_盗火文档,
        正攻,
    }





    public enum P3Guide_BhPriStgEnum
    {
        HDT,
        HDT三麻取反,
        THD,
        TDN,
        美式T2泥3,
    }



    public enum P3Guide_BhStgEnum
    {
        一人一根线,
        攻1禁2接两根,
    }


    public enum P3Guide_BlizStgEnum
    {
        从上下引导后四角_盗火文档,
        从场中引导后四角_POIKOS,
        从场中引导后上下_NoCCHH,
    }


    private void P3Guide_Init(ScriptAccessory sa)
    {
        P3Guide__runId++;
        sa.DebugMsg($"脚本 {P3Guide_Name} v{P3Guide_Version}{P3Guide_DebugVersion} 完成初始化，_runId {P3Guide__runId}");
        P3Guide__pd.Init(sa, "初始化");
        P3Guide__pdCaptain.Init(sa, "初始化");
        lock (P3Guide__pd)
            P3Guide__oneFirePlayers.Clear();
        P3Guide__udmP3Param.Reset(sa);
        if (P3Guide_P3B1CaptainMode)
            sa.Method.MarkClear();
    }

    [ScriptMethod(name: "P3 · 测试项：黑洞指挥模式测试 /e kdyhd", eventType: EventTypeEnum.Chat, eventCondition: ["Type:Echo", "Message:kdyhd"], userControl: true)]
    public void P3Guide_黑洞指挥模式测试(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_P3B1CaptainMode)
            return;
        lock (this)
        {
            P3Guide__pdCaptain.Init(sa, "测试");
            var(priority, normalized) = P3Guide_构筑指挥优先级字段(P3Guide_BhMarkPriority);
            sa.Method.SendChat($"/e 实际作用值：{normalized}");
            P3Guide__pdCaptain.AddPriorities(priority);
            for (int i = 0; i < P3Guide__pdCaptain.Priorities.Count; i++)
            {
                var kvp = P3Guide__pdCaptain.SelectSpecificPriorityIndex(i);
                var marker = P3Guide_GetMarkTypeByRankBh(i, P3Guide__udmP3Param.黑洞三麻取反);
                sa.MarkPlayerByIdx(kvp.Key, marker);
                sa.Method.SendChat($"/e 可达鸭光明正大地给 {sa.GetPlayerJobByIndex(kvp.Key)} 标上了 {marker}");
            }
        }
    }

    [ScriptMethod(name: "P3 · P3_分P_重构", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47842"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3_分P_重构(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.当前阶段 = 3000;
        sa.DebugMsg($"当前阶段为：P3 重构 {P3Guide__udmP3Param.当前阶段}");
    }

    [ScriptMethod(name: "P3 · *P3B_重构时恢复凯夫卡透明度", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47842)$"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B_重构时恢复凯夫卡透明度(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        var obj = sa.GetById(ev.SourceId);
        sa.AlphaModify(obj, 1f, currentAlpha => currentAlpha <= 0.8f);
    }

    [ScriptMethod(name: "P3 · P3_获得艾克斯迪司ObjId", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49891"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3_获得艾克斯迪司ObjId(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.ObjectId_艾克斯迪司 = ev.SourceId;
        sa.DebugMsg($"{P3Guide__udmP3Param.ObjectId_艾克斯迪司:X8}");
        // 顺便恢复透明度
        var obj = sa.GetById(ev.SourceId);
        sa.AlphaModify(obj, 1f, currentAlpha => currentAlpha <= 0.8f);
    }

    [ScriptMethod(name: "P3 · P3_获得卡奥斯ObjId", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49890"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3_获得卡奥斯ObjId(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.ObjectId_卡奥斯 = ev.SourceId;
        sa.DebugMsg($"{P3Guide__udmP3Param.ObjectId_卡奥斯:X8}");
        // 顺便恢复透明度
        var obj = sa.GetById(ev.SourceId);
        sa.AlphaModify(obj, 1f, currentAlpha => currentAlpha <= 0.8f);
    }

    [ScriptMethod(name: "P3 · *P3_防火墙_屏蔽无效目标", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:49890"], userControl: true)]
    public void P3Guide_P3_防火墙_屏蔽无效目标(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_SpecialMode)
            return;
        if (P3Guide__udmP3Param.防火墙已开启)
            return;
        P3Guide__udmP3Param.防火墙已开启 = true;
        P3Guide__udmP3Param.判断防火墙目标Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        const uint chaos_buff = 4192;
        const uint exdeath_buff = 4194;
        const int 应战卡奥斯 = 1;
        const int 应战艾克斯迪司 = 2;
        const int 应战双人 = 3;
        const int 没有应战 = 4;
        void Action()
        {
            var myObject = sa.Data.MyObject;
            if (myObject is null)
                return;
            int currentState = (myObject.HasStatus(chaos_buff), myObject.HasStatus(exdeath_buff)) switch
            {
                (true, false) => 应战卡奥斯,
                (false, true) => 应战艾克斯迪司,
                (false, false) => 没有应战,
                _ => 应战双人
            };
            if (sa.GetMyIndex() <= 1)
            {
                // 坦克职业不参与
                currentState = 应战双人;
            }

            if (currentState == P3Guide__udmP3Param.上一次防火墙状态 && P3Guide__udmP3Param.上一次防火墙状态 != 0)
                return;
            P3Guide__udmP3Param.上一次防火墙状态 = currentState;
            switch (currentState)
            {
                case 应战卡奥斯:
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯), true);
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司), false);
                    break;
                case 应战艾克斯迪司:
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯), false);
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司), true);
                    break;
                default:
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯), true);
                    sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司), true);
                    break;
            };
        }
    }

    [ScriptMethod(name: "P3 · P3_狂暴前解除防火墙", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47878", "TargetIndex:1"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3_狂暴前解除防火墙(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯), true);
        sa.SetTargetable(sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司), true);
        P3Guide__udmP3Param.防火墙已开启 = false;
    }

    [ScriptMethod(name: "P3 · P3_根据Buff判断MTST", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(419[24])$"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3_根据Buff判断MTST(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        const uint chaos_buff = 4192;
        const uint exdeath_buff = 4194;
        var idx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        if (idx is < 0 or >= 2)
            return;
        var statusId = ev.StatusId;
        P3Guide__udmP3Param.拉艾克斯迪司的是MT = idx switch
        {
            0 => statusId == exdeath_buff,
            1 => statusId == chaos_buff
        };
        sa.DebugMsg($"{sa.GetPlayerJobByIndex(idx)} 获得 {statusId}，拉艾克斯迪司的是 {(P3Guide__udmP3Param.拉艾克斯迪司的是MT ? "MT" : "ST")}");
    }

    [ScriptMethod(name: "P3 · P3A_一运分P_深层痛楚", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47858"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_一运分P_深层痛楚(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        lock (P3Guide__pd)
            P3Guide__oneFirePlayers.Clear();
        P3Guide__pd.Init(sa, "P3一运");
        P3Guide__pd.AddPriorities([1, 2, 3, 4, 5, 6, 7, 8]);
        P3Guide__udmP3Param.当前阶段 = 3100;
        sa.DebugMsg($"当前阶段为：P3 一运 深层痛楚 {P3Guide__udmP3Param.当前阶段}");
    }

    [ScriptMethod(name: "P3 · P3A_状态添加记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(160[0123])$", "SourceId:E0000000"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_状态添加(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3100)
            return;
        const uint 混沌之炎 = 1600;
        const uint 混沌之水 = 1601;
        const uint 混沌之风 = 1602;
        const uint 混沌之逆风 = 1603;
        lock (P3Guide__pd)
        {
            var statusId = ev.StatusId;
            var playerIdx = sa.GetPlayerIdIndex((uint)ev.TargetId);
            if (statusId == 混沌之炎 && playerIdx >= 0)
                P3Guide__oneFirePlayers.Add((uint)ev.TargetId);
            var priVal = ev.StatusId switch
            {
                混沌之炎 => 100,
                混沌之水 => 200,
                混沌之风 => 10,
                混沌之逆风 => 20,
                _ => 0
            };
            P3Guide__pd.AddPriority(playerIdx, priVal);
            P3Guide__udmP3Param.一运状态记录次数++;
            sa.DebugMsg($"记录到状态 {statusId} / {priVal} 于角色 {P3Guide_Role[playerIdx]}");
            if (P3Guide__udmP3Param.一运状态记录完毕())
                P3Guide__udmP3Param.一运状态记录.Set();
            if (statusId != 混沌之炎)
                return;
            var statusTime = ev.DurationMilliseconds();
            P3Guide__udmP3Param.是长火 = statusTime > 30000;
        }
    }

    [ScriptMethod(name: "P3 · P3A_水晶生成记录", eventType: EventTypeEnum.ObjectChanged, eventCondition: ["Operate:Add", "DataId:regex:^(201529[012])$"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_水晶生成记录(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3100)
            return;
        const uint 火水晶 = 2015290;
        const uint 水水晶 = 2015291;
        const uint 风水晶 = 2015292;
        var region = ev.SourcePosition.GetRadian(P3Guide_Center).RadianToRegion(4);
        var dataId = ev.DataId();
        switch (dataId)
        {
            case 火水晶:
                P3Guide__udmP3Param.火水晶方位 = region;
                break;
            case 水水晶:
                P3Guide__udmP3Param.水水晶方位 = region;
                break;
            case 风水晶:
                P3Guide__udmP3Param.风水晶方位 = region;
                break;
        }

        sa.DebugMsg($"记录到水晶 {dataId} 于方位 {region}");
        if (!P3Guide__udmP3Param.水晶状态记录完毕())
            return;
        P3Guide__udmP3Param.无水晶方位 = 6 - P3Guide__udmP3Param.火水晶方位 - P3Guide__udmP3Param.水水晶方位 - P3Guide__udmP3Param.风水晶方位;
        P3Guide__udmP3Param.一运水晶记录.Set();
    }

    [ScriptMethod(name: "P3 · P3A_暴雷死刑目标连线", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47881"], userControl: true)]
    public void P3Guide_P3A_暴雷死刑目标连线(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        var color = new Vector4(0.1f, 1f, 1f, 1f);
        var dp = sa.DrawLine(ev.SourceId, 0, 0, 8000, $"艾克斯迪司与死刑目标连线", 0, 1, 40, color, byY: true, draw: false);
        dp.TargetResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
        dp.TargetOrderIndex = 1;
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Line, dp);
    }

    [ScriptMethod(name: "P3 · P3A_暴雷死刑通用提示", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47881"], userControl: true)]
    public void P3Guide_P3A_暴雷死刑通用提示(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 <= 3101)
            return;
        sa.TextInfo($"艾克斯迪司 靠近死刑", 3000);
        sa.TTS($"艾克斯迪司 靠近死刑", 3);
    }

    [ScriptMethod(name: "P3 · P3A_经纬聚爆（仅记录）", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47869|47870)$"], userControl: false)]
    public void P3Guide_P3A_经纬聚爆第一段(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.ObjectId_卡奥斯 = ev.SourceId;
    }

    [ScriptMethod(name: "P3 · P3A_暴雷钢铁（仅记录）", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47890"], userControl: false)]
    public void P3Guide_P3A_暴雷钢铁(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3100)
            return;
        P3Guide__udmP3Param.ObjectId_艾克斯迪司 = ev.SourceId;
    }

    [ScriptMethod(name: "P3 · *P3A_移除暴雷连线", eventType: EventTypeEnum.VfxEvent, eventCondition: ["Type:Channeling", "Id:64"], userControl: true)]
    public void P3Guide_P3A_移除暴雷连线(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (!P3Guide_SpecialMode)
                return;
            var runId = P3Guide__runId;
            var obj = sa.GetById(ev.TargetId);
            sa.WriteVisible(obj, false);
            await ScriptRuntime.Delay(sa, 7000);
            if (runId != P3Guide__runId)
                return;
            sa.WriteVisible(obj, true);
        });
    }

    [ScriptMethod(name: "P3 · P3A_深层痛楚判定", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47858"], suppress: 10000, userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_深层痛楚判定(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3100)
            return;
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.一运状态记录, 2000))
            return;
        sa.DebugMsg($"一运状态记录完毕");
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.一运水晶记录, 2000))
            return;
        sa.DebugMsg($"一运水晶记录完毕");
        P3Guide__udmP3Param.一运状态记录.Reset();
        P3Guide__udmP3Param.一运水晶记录.Reset();
        P3Guide__udmP3Param.成员分组(sa, P3Guide__pd);
        sa.DebugMsg($"成员分组完毕");
        P3Guide__udmP3Param.一水火准备.Set();
    }

    [ScriptMethod(name: "P3 · P3A_一水火指路", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47858"], suppress: 10000, userControl: true)]
    public void P3Guide_P3A_一水火指路(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            var runId = P3Guide__runId;
            if (P3Guide__udmP3Param.当前阶段 != 3100)
                return;
            if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.一水火准备, 2000))
            {
                // 沿用本地脚本的回退思路：准备信号超时不延长等待，改从当前可验证的数据单独补指路。
                if (runId != P3Guide__runId || P3Guide__udmP3Param.当前阶段 != 3100)
                    return;
                P3Guide_TryLocalTankBossGuide(sa, runId);
                await ScriptRuntime.Delay(sa, 6000);
                if (runId == P3Guide__runId && P3Guide__udmP3Param.当前阶段 == 3100)
                    P3Guide_TryLocalWaterFireGuide(sa, P3Guide__udmP3Param.一水火指路与绘图时间);
                P3Guide__udmP3Param.一水火准备.Reset();
                return;
            }
            sa.DebugMsg($"开始");
            var myIndex = sa.GetMyIndex();
            // 艾克斯迪司 ST 无水晶
            if (myIndex == (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 0 : 1))
            {
                var aimRegion = P3Guide_BoAStg switch
                {
                    P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 => P3Guide__udmP3Param.水水晶方位,
                    _ => P3Guide__udmP3Param.无水晶方位
                };
                P3Guide_执行P3拉怪指路逻辑(sa, "艾克斯迪司", aimRegion, 6500, false);
            }
            // 卡奥斯 MT 正攻场中，逃课风水晶
            else if (myIndex == (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 1 : 0))
            {
                var toCenter = P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻;
                var aimRegion = P3Guide_BoAStg switch
                {
                    P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 => P3Guide__udmP3Param.火水晶方位,
                    _ => P3Guide__udmP3Param.风水晶方位
                };
                P3Guide_执行P3拉怪指路逻辑(sa, "卡奥斯", aimRegion, 6500, toCenter);
            }

            await ScriptRuntime.Delay(sa, 8000);
            if (runId != P3Guide__runId)
                return;
            P3Guide_执行水火指路逻辑(sa, P3Guide__udmP3Param.一水火指路与绘图时间);
            P3Guide__udmP3Param.一水火准备.Reset();
        });
    }

    private bool P3Guide_TryLocalTankBossGuide(ScriptAccessory sa, int runId)
    {
        if (runId != P3Guide__runId || P3Guide__udmP3Param.当前阶段 != 3100 || sa.GetMyIndex() is < 0 or > 1)
            return false;
        if (!P3Guide_TryGetLocalCrystalRegions(sa, out int fire, out int water, out int wind))
            return false;
        int myIndex = sa.GetMyIndex();
        bool pullsExdeath = myIndex == (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 0 : 1);
        int region = pullsExdeath
            ? (P3Guide_BoAStg == P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 ? water : 6 - fire - water - wind)
            : (P3Guide_BoAStg == P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 ? fire : wind);
        P3Guide_执行P3拉怪指路逻辑(sa, pullsExdeath ? "艾克斯迪司" : "卡奥斯", region, 6500,
            !pullsExdeath && P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻);
        return true;
    }

    private bool P3Guide_TryGetLocalCrystalRegions(ScriptAccessory sa, out int fireRegion, out int waterRegion, out int windRegion)
    {
        fireRegion = P3Guide__udmP3Param.火水晶方位;
        waterRegion = P3Guide__udmP3Param.水水晶方位;
        windRegion = P3Guide__udmP3Param.风水晶方位;
        if (P3Guide_LocalCrystalRegionsValid(fireRegion, waterRegion, windRegion))
            return true;

        var crystals = sa.Data.Objects.Where(o => o.DataId is 2015290 or 2015291 or 2015292).ToArray();
        if (crystals.Length != 3 || crystals.Select(o => o.DataId).Distinct().Count() != 3)
            return false;
        foreach (var crystal in crystals)
        {
            var region = crystal.Position.GetRadian(P3Guide_Center).RadianToRegion(4);
            switch (crystal.DataId)
            {
                case 2015290: fireRegion = region; break;
                case 2015291: waterRegion = region; break;
                case 2015292: windRegion = region; break;
            }
        }
        return P3Guide_LocalCrystalRegionsValid(fireRegion, waterRegion, windRegion);
    }

    private static bool P3Guide_LocalCrystalRegionsValid(int fire, int water, int wind) =>
        fire is >= 0 and <= 3 && water is >= 0 and <= 3 && wind is >= 0 and <= 3 &&
        fire != water && fire != wind && water != wind;

    private bool P3Guide_TryLocalWaterFireGuide(ScriptAccessory sa, int destroyTime)
    {
        if (P3Guide_BoAStg != P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 ||
            !P3Guide_TryGetLocalCrystalRegions(sa, out int fire, out _, out _) || destroyTime <= 0)
            return false;

        uint[] firePlayers;
        lock (P3Guide__pd)
            firePlayers = P3Guide__oneFirePlayers.ToArray();
        if (firePlayers.Length != 2)
        {
            firePlayers = sa.Data.Objects.OfType<IPlayerCharacter>()
                .Where(p => p.IsValid() && p.StatusList.Any(s => s.StatusId == 1600))
                .Select(p => p.EntityId).Distinct().ToArray();
        }
        if (firePlayers.Length != 2)
            return false;

        // 夜音一运火组固定为两名1600持有者；按队伍顺序确定左右，和原PriorityDict分组顺序一致。
        var party = sa.Data.PartyList.ToArray();
        if (party.Length != 8 || firePlayers.Any(id => !party.Contains(id)))
            return false;
        var orderedFirePlayers = firePlayers.OrderBy(id => Array.IndexOf(party, id)).ToArray();
        var myId = sa.Data.Me;
        if (myId == orderedFirePlayers[0] || myId == orderedFirePlayers[1])
        {
            P3Guide__udmP3Param.火水晶方位 = fire;
            P3Guide_DrawFireGuide_YY_Wf(sa, myId == orderedFirePlayers[0] ? 0 : 1, destroyTime);
        }
        else
        {
            P3Guide_DrawToCrystal(sa, fire, destroyTime, "风水去水");
            sa.TextInfo("原地处理月环", 6000);
            sa.TTS("原地处理月环", 3);
        }
        return true;
    }

    private void P3Guide_执行P3拉怪指路逻辑(ScriptAccessory sa, string bossStr, int region, int destroyTime, bool toCenter = false)
    {
        string regionStr;
        Vector3 guidePos;
        if (toCenter)
        {
            guidePos = P3Guide_Center;
            regionStr = "场中";
        }
        else
        {
            guidePos = P3Guide__udmP3Param.基于水晶旋转(P3Guide_CrystalBasePos, region);
            regionStr = region switch
            {
                0 => "右下",
                1 => "右上",
                2 => "左上",
                _ => "左下"
            };
        }

        sa.DrawGuidance(guidePos, 0, destroyTime, $"执行P3拉怪指路逻辑 {bossStr}", sa.Data.DefaultSafeColor);
        sa.TextInfo($"将 {bossStr} 拉到{regionStr}", 3000);
        sa.TTS($"将{bossStr}拉到{regionStr}", 3);
    }

    private void P3Guide_执行水火指路逻辑(ScriptAccessory sa, int destroyTime)
    {
        var myIndex = sa.GetMyIndex();
        var myPriVal = P3Guide__pd.Priorities[myIndex];
        var windIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.风组, myIndex);
        var waterIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.水组, myIndex);
        var fireIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.火组, myIndex);
        switch (P3Guide_BoAStg)
        {
            case P3Guide_BoAStgEnum.正攻:
                if (windIndex >= 0)
                    P3Guide_DrawWindGuideAroundCrystal_Wf(sa, windIndex, destroyTime);
                if (waterIndex >= 0)
                    P3Guide_DrawWaterGuideAlongCrystal_Wf(sa, waterIndex, myPriVal, destroyTime);
                if (fireIndex >= 0)
                    P3Guide_DrawFireGuideAlongCrystal_Wf(sa, fireIndex, myPriVal, destroyTime);
                break;
            case P3Guide_BoAStgEnum.TLB_相反水晶_盗火文档:
                if (windIndex >= 0)
                    P3Guide_DrawWindGuideAroundCrystal_Wf(sa, windIndex, destroyTime);
                if (waterIndex >= 0)
                {
                    P3Guide_DrawToCrystal(sa, P3Guide__udmP3Param.火水晶方位, destroyTime, $"水组去火");
                    sa.TextInfo($"靠近火水晶，集合放月环", 6000);
                    sa.TTS($"靠近火水晶 集合放月环", 3);
                }

                if (fireIndex >= 0)
                {
                    P3Guide_DrawToCrystal(sa, P3Guide__udmP3Param.水水晶方位, destroyTime, $"火组去水");
                    sa.TextInfo($"靠近水水晶，分散放钢铁", 6000);
                    sa.TTS($"靠近水水晶 分散放钢铁", 3);
                }

                break;
            case P3Guide_BoAStgEnum.TLB_纯固定_NoCCHH:
                P3Guide_DrawGuide_CCHH_Wf(sa, destroyTime);
                P3Guide_DrawGuideLine_CCHH_Wf(sa, destroyTime);
                break;
            case P3Guide_BoAStgEnum.TLB_拉火水晶_夜音:
                if (fireIndex >= 0)
                    P3Guide_DrawFireGuide_YY_Wf(sa, fireIndex, destroyTime);
                else
                {
                    P3Guide_DrawToCrystal(sa, P3Guide__udmP3Param.火水晶方位, destroyTime, $"风水去水");
                    sa.TextInfo($"原地处理月环", 6000);
                    sa.TTS($"原地处理月环", 3);
                }

                break;
        // case BoAStgEnum.TLB_火炸人群_OverClock:
        //     break;
        }
    }

    private void P3Guide_DrawFireGuide_YY_Wf(ScriptAccessory sa, int fireIndex, int destroyTime)
    {
        float angleBias = fireIndex switch
        {
            0 => -45f,
            1 => 45f,
            _ => 45f
        };
        var basePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, -10f);
        var guidePos = basePos.RotateAndExtend(P3Guide_CrystalBasePos, angleBias.DegToRad());
        if (P3Guide__udmP3Param.当前轮为火())
        {
            sa.TextInfo($"远离 放火钢铁", 6000);
            sa.TTS($"远离放火钢铁", 3);
        }
        else
        {
            sa.TextInfo($"远离 吃水钢铁", 6000);
            sa.TTS($"远离吃水钢铁", 3);
        }

        guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.火水晶方位);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawFireGuide_YY_Wf 指路", sa.Data.DefaultSafeColor);
        sa.DebugMsg($"玩家为火组第 {fireIndex}，基于水晶逆时针旋转 {angleBias} deg");
    }

    private void P3Guide_DrawGuide_CCHH_Wf(ScriptAccessory sa, int destroyTime)
    {
        var myIndex = sa.GetMyIndex();
        float angleBias = myIndex switch
        {
            0 => -135f,
            1 => 135f,
            4 => -45f,
            5 => 45f,
            2 => -30f,
            3 => 30f,
            6 => -75f,
            7 => 75f,
            _ => 75f
        };
        bool isMelee = (myIndex % 4) <= 1;
        var basePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, isMelee ? -4f : -14.5f);
        var guidePos = basePos.RotateAndExtend(P3Guide_CrystalBasePos, angleBias.DegToRad());
        // 检查近战组是否有水 Buff，且该轮为水，则站脚下等月环
        if (!P3Guide__udmP3Param.当前轮为火() && P3Guide__udmP3Param.水组有近战(sa) && isMelee)
        {
            guidePos = P3Guide_CrystalBasePos;
            sa.TextInfo($"集合放月环", 6000);
            sa.TTS($"集合放月环", 3);
        }
        else
        {
            sa.TextInfo($"避开钢铁月环", 6000);
            sa.TTS($"避开钢铁月环", 3);
        }

        guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.风水晶方位);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawGuide_CCHH_Wf 指路", sa.Data.DefaultSafeColor);
    }

    private void P3Guide_DrawGuideLine_CCHH_Wf(ScriptAccessory sa, int destroyTime)
    {
        var myIndex = sa.GetMyIndex();
        bool isMelee = (myIndex % 4) <= 1;
        var windCrystalPos = P3Guide__udmP3Param.基于水晶旋转(P3Guide_CrystalBasePos, P3Guide__udmP3Param.风水晶方位);
        var baseRadian = 180f.DegToRad() + windCrystalPos.GetRadian(P3Guide_Center);
        if (isMelee)
        {
            List<float> biasDeg = [-135, 135, -45, 45];
            for (int i = 0; i < 4; i++)
            {
                var dp = sa.DrawLine(windCrystalPos, 0, 0, destroyTime, $"DrawStaticGuideLine 指引线{i}", baseRadian + biasDeg[i].DegToRad(), 20f, 50f, sa.Data.DefaultSafeColor, draw: false);
                dp.Color = i switch
                {
                    0 or 1 => new Vector4(0.1f, 0.1f, 1f, 1), // Tank
                    _ => new Vector4(1, 0.1f, 0.1f, 1), // DPS
                };
                DrawTools.Send(sa, DrawModeEnum.Default, DrawTypeEnum.Line, dp);
            }
        }
        else
        {
            List<float> biasDeg = [-30, 30, -75, 75];
            for (int i = 0; i < 4; i++)
            {
                var dp = sa.DrawLine(windCrystalPos, 0, 0, destroyTime, $"DrawStaticGuideLine 指引线{i}", baseRadian + biasDeg[i].DegToRad(), 20f, 50f, sa.Data.DefaultSafeColor, draw: false);
                dp.Color = i switch
                {
                    0 or 1 => new Vector4(0.1f, 1f, 0.1f, 1), // Healer
                    _ => new Vector4(1, 0.1f, 0.1f, 1), // DPS
                };
                DrawTools.Send(sa, DrawModeEnum.Default, DrawTypeEnum.Line, dp);
            }
        }
    }

    private void P3Guide_DrawWindGuideAroundCrystal_Wf(ScriptAccessory sa, int windIndex, int destroyTime)
    {
        List<float> angleBias = [-30, -15, 15, 30];
        var guidePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, angleBias[windIndex].DegToRad());
        guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.风水晶方位);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawWindGuideByBuffAndIndex_Wf 风组指路", sa.Data.DefaultSafeColor);
        var dir = windIndex >= 2 ? "右" : "左";
        sa.TextInfo(P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻 ? $"面向场中，前往 风水晶{dir} 吃分摊" : $"前往 风水晶", 6000);
        sa.TTS(P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻 ? $"前往 风水晶{dir} 吃分摊" : $"前往风水晶", 3);
    }

    private void P3Guide_DrawWaterGuideAlongCrystal_Wf(ScriptAccessory sa, int waterIndex, int myPriVal, int destroyTime)
    {
        Vector3 guidePos;
        if (P3Guide__udmP3Param.当前轮为火())
        {
            guidePos = P3Guide_Center;
            P3Guide_DrawCrystalSightAvoid(sa, P3Guide__udmP3Param.火水晶方位, myPriVal, destroyTime);
            guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.水水晶方位);
            var needBackStr = P3Guide__udmP3Param.需要背对(myPriVal) ? "背对" : "面向";
            sa.TextInfo($"前往场中 {needBackStr}火水晶 吃火", 6000);
            sa.TTS($"前往场中{needBackStr}火水晶吃火", 3);
        }
        else
        {
            List<float> distanceBias = [-10, 4];
            guidePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, distanceBias[waterIndex]);
            guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.水水晶方位);
            var dir = waterIndex >= 1 ? "外" : "内";
            sa.TextInfo($"前往 水水晶{dir} 准备判定", 6000);
            sa.TTS($"前往 水水晶{dir} 准备判定", 3);
        }

        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawWaterGuideAlongCrystal_Wf 水组指路", sa.Data.DefaultSafeColor);
    }

    private void P3Guide_DrawFireGuideAlongCrystal_Wf(ScriptAccessory sa, int fireIndex, int myPriVal, int destroyTime)
    {
        Vector3 guidePos;
        if (P3Guide__udmP3Param.当前轮为火())
        {
            List<float> distanceBias = [-10, 4];
            guidePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, distanceBias[fireIndex]);
            guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.火水晶方位);
            var dir = fireIndex >= 1 ? "外" : "内";
            sa.TextInfo($"前往 火水晶{dir} 准备判定", 6000);
            sa.TTS($"前往 火水晶{dir} 准备判定", 3);
        }
        else
        {
            guidePos = P3Guide_Center;
            P3Guide_DrawCrystalSightAvoid(sa, P3Guide__udmP3Param.水水晶方位, myPriVal, destroyTime);
            guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.火水晶方位);
            var needBackStr = P3Guide__udmP3Param.需要背对(myPriVal) ? "背对" : "面向";
            sa.TextInfo($"前往场中 {needBackStr}水水晶 吃火", 6000);
            sa.TTS($"前往场中{needBackStr}水水晶吃火", 3);
        }

        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawFireGuideWf 火组指路", sa.Data.DefaultSafeColor);
    }

    private void P3Guide_DrawToCrystal(ScriptAccessory sa, int crystalRegion, int destroyTime, string name)
    {
        var guidePos = P3Guide__udmP3Param.基于水晶旋转(P3Guide_CrystalBasePos, crystalRegion);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawToCrystal {name}", sa.Data.DefaultSafeColor);
    }

    private void P3Guide_DrawCrystalSightAvoid(ScriptAccessory sa, int crystalRegion, int myPriVal, int destroyTime)
    {
        var needBack = P3Guide__udmP3Param.需要背对(myPriVal);
        var sightRegion = crystalRegion + (needBack ? 0 : 2);
        P3Guide_DrawFacingArrow(sa, sightRegion, false, $"DrawCrystalSightAvoid 面向辅助自身", destroyTime);
        P3Guide_DrawFacingArrow(sa, sightRegion, true, $"DrawCrystalSightAvoid 面向辅助正确面向", destroyTime);
    }

    void P3Guide_DrawFacingArrow(ScriptAccessory sa, int dir, bool isSupport, string name, int destroyTime)
    {
        var dp = sa.DrawLine(sa.Data.Me, 0, 0, destroyTime, name, isSupport ? (45f + dir * 90f).DegToRad() : 0, 1f, 4.5f, isSupport ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor, draw: false);
        dp.FixRotation = isSupport;
        DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
    }

    private void P3Guide_DrawGroupCircle(ScriptAccessory sa, List<KeyValuePair<int, int>> group, string name, Vector4 color, float scale, int destroyTime)
    {
        for (var i = 0; i < group.Count; i++)
            sa.DrawCircle(sa.Data.PartyList[group[i].Key], 0, destroyTime, $"{name}钢铁{i + 1}", scale, color);
    }

    [ScriptMethod(name: "P3 · P3A_暴雷一死刑提示", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47881"], userControl: true)]
    public void P3Guide_P3A_暴雷一死刑提示(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3100)
            return;
        P3Guide__udmP3Param.当前阶段 = 3101;
        sa.DebugMsg($"暴雷死刑，一水火结束");
        if (sa.GetMyIndex() != (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 0 : 1))
            return;
        sa.DrawGuidance(ev.TargetId, 0, 5000, $"P3A_暴雷_死刑", sa.Data.DefaultSafeColor);
        sa.TextInfo($"前往 艾克斯迪司 脚下吃死刑", 3000);
        sa.TTS($"前往艾克斯迪司脚下吃死刑", 3);
    }

    [ScriptMethod(name: "P3 · P3A_暴雷死刑后_拉Boss提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47884"], suppress: 10000, userControl: true)]
    public void P3Guide_P3A_暴雷死刑后_拉Boss提示(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3101)
            return;
        P3Guide__udmP3Param.当前阶段 = 3102;
        // 非正攻情况下，死刑后，艾克斯迪司回人群
        if (sa.GetMyIndex() == (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 0 : 1))
        {
            if (P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻)
                return;
            var aimRegion = P3Guide_BoAStg switch
            {
                P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 => P3Guide__udmP3Param.火水晶方位,
                _ => P3Guide__udmP3Param.风水晶方位
            };
            P3Guide_执行P3拉怪指路逻辑(sa, "艾克斯迪司", aimRegion, 4000, false);
            sa.DebugMsg($"暴雷死刑结束，ST 拉艾克斯迪司");
        }

        // 正攻情况下，死刑后，卡奥斯去场中
        if (sa.GetMyIndex() == (P3Guide__udmP3Param.拉艾克斯迪司的是MT ? 1 : 0))
        {
            if (P3Guide_BoAStg != P3Guide_BoAStgEnum.正攻)
                return;
            P3Guide_执行P3拉怪指路逻辑(sa, "卡奥斯", 0, 4000, true);
            sa.DebugMsg($"暴雷死刑结束，MT 拉卡奥斯去场中");
        }
    }

    [ScriptMethod(name: "P3 · P3A_二水火阶段推进", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47869|47870)$"], suppress: 10000, userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_二水火阶段推进(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3102)
            return;
        P3Guide__udmP3Param.当前阶段 = 3110;
        sa.DebugMsg($"二水火开始，转阶段 {P3Guide__udmP3Param.当前阶段}");
    }

    [ScriptMethod(name: "P3 · P3A_二水火指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47869|47870)$"], suppress: 10000, userControl: true)]
    public void P3Guide_P3A_二水火指路(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3102 && P3Guide__udmP3Param.当前阶段 != 3110)
            return;
        sa.DebugMsg($"开始");
        P3Guide_执行水火指路逻辑(sa, P3Guide__udmP3Param.二水火指路与绘图时间);
    }

    [ScriptMethod(name: "P3 · P3A_二水火结束阶段推进", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(4786[01])$"], suppress: 10000, userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_二水火结束阶段推进(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3110)
            return;
        P3Guide__udmP3Param.当前阶段 = 3111;
        sa.DebugMsg($"二水火结束，转阶段 {P3Guide__udmP3Param.当前阶段}");
    }

    [ScriptMethod(name: "P3 · P3A_二水火结束拉怪提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(4786[01])$"], suppress: 10000, userControl: true)]
    public void P3Guide_P3A_二水火结束(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3110 && P3Guide__udmP3Param.当前阶段 != 3111)
            return;
        /*
         * 混沌之水月环 混沌之水 47862
         * 混沌之水引发的钢铁 海啸 47861
         * 混沌之火钢铁 混沌之炎 47859
         * 混沌之火引发的月环 烈焰 47860
         * 混沌之风引发的分摊 龙卷风 47864
         */
        // 根据海啸/烈焰与当前阶段判断二水火的结束
        sa.DebugMsg($"二水火结束，当前阶段 {P3Guide__udmP3Param.当前阶段}");
        var myIndex = sa.GetMyIndex();
        if (myIndex <= 1)
            P3Guide_执行二水火后拉怪指路逻辑(sa, true);
        else if (myIndex == 6)
            P3Guide_执行二水火后引导指路逻辑(sa);
        else
            P3Guide_执行二水火后拉怪指路逻辑(sa, false);
    }

    private void P3Guide_执行二水火后拉怪指路逻辑(ScriptAccessory sa, bool isTank)
    {
        var aimRegion = P3Guide_BoAStg switch
        {
            P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 => P3Guide__udmP3Param.火水晶方位,
            _ => P3Guide__udmP3Param.风水晶方位
        };
        var guidePos = P3Guide__udmP3Param.基于水晶旋转(P3Guide_CrystalBasePos, aimRegion);
        sa.DrawGuidance(guidePos, 0, 6500, $"执行二水火后拉怪指路逻辑 拉怪", sa.Data.DefaultSafeColor);
        var dirStr = aimRegion switch
        {
            0 => "右下",
            1 => "右上",
            2 => "左上",
            _ => "左下"
        };
        sa.TextInfo(isTank ? $"将 双BOSS 拉到{dirStr}" : $"于 {dirStr} 集合", 3000);
        sa.TTS(isTank ? $"将双BOSS拉到{dirStr}" : $"于 {dirStr} 集合", 3);
    }

    private void P3Guide_执行二水火后引导指路逻辑(ScriptAccessory sa)
    {
        var aimRegion = P3Guide_BoAStg switch
        {
            // 火对面是水
            P3Guide_BoAStgEnum.TLB_拉火水晶_夜音 => P3Guide__udmP3Param.水水晶方位,
            // 风对面是无
            _ => P3Guide__udmP3Param.无水晶方位
        };
        var guidePos = P3Guide__udmP3Param.基于水晶旋转(P3Guide_CrystalBasePos, aimRegion);
        sa.DrawGuidance(guidePos, 0, 6500, $"执行二水火后引导指路逻辑 引导", sa.Data.DefaultSafeColor);
        var dirStr = aimRegion switch
        {
            0 => "右下",
            1 => "右上",
            2 => "左上",
            _ => "左下"
        };
        sa.TextInfo($"去{dirStr} 引导超级跳", 3000);
        sa.TTS($"去{dirStr}引导超级跳", 3);
    }

    [ScriptMethod(name: "P3 · P3A_真空波", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47891)$"], userControl: true)]
    public void P3Guide_P3A_真空波(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3111)
            return;
        sa.DebugMsg($"开始");
        if (P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻)
            P3Guide_执行真空波正攻指路逻辑(sa);
        else
            // 其余逃课都是执行固定站位逻辑
            P3Guide_执行真空波逃课指路逻辑(sa);
    }

    [ScriptMethod(name: "P3 · *P3A_真空波读条期间卡奥斯透明", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47891)$"], userControl: true)]
    public void P3Guide_P3A_真空波读条期间卡奥斯透明(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (!P3Guide_SpecialMode)
                return;
            if (P3Guide__udmP3Param.当前阶段 != 3111)
                return;
            sa.DebugMsg($"执行");
            var runId = P3Guide__runId;
            var obj = sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯);
            sa.AlphaModify(obj, 0.3f);
            await ScriptRuntime.Delay(sa, 8000);
            if (runId != P3Guide__runId)
                return;
            sa.AlphaModify(obj, 1f);
        });
    }

    [ScriptMethod(name: "P3 · P3A_真空波指引线", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47891)$"], userControl: true)]
    public void P3Guide_P3A_真空波指引线(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3111)
            return;
        P3Guide_DrawStaticGuideLineVw(sa, P3Guide__udmP3Param.真空波指路时间);
    }

    [ScriptMethod(name: "P3 · P3A_真空波后分摊", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:regex:^(47891)$"], suppress: 10000, userControl: true)]
    public void P3Guide_P3A_真空波后分摊(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        // 坦克 LB 解法的分摊范围由灵视版绘制，其余解法保留 Usami 补充。
        if (phase3sub2_tankLimitBreakStrat)
            return;
        if (P3Guide__udmP3Param.当前阶段 != 3111)
            return;
        sa.DebugMsg($"击退后分摊");
        if (P3Guide_BoAStg == P3Guide_BoAStgEnum.正攻)
            P3Guide_DrawGroupCircle(sa, P3Guide__udmP3Param.风组, "P3A_真空波后分摊", sa.Data.DefaultSafeColor, 6, 4000);
        else
        {
            var myIndex = sa.GetMyIndex();
            List<int> partner = [2, 3, 0, 1];
            for (var i = 0; i < 4; i++)
                sa.DrawCircle(sa.Data.PartyList[i + (myIndex < 4 ? 4 : 0)], 0, 4000, $"真空波分摊 {i}", 6, i == partner[myIndex % 4] ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor);
        }
    }

    private void P3Guide_执行真空波正攻指路逻辑(ScriptAccessory sa)
    {
        var myIndex = sa.GetMyIndex();
        var myPriVal = P3Guide__pd.Priorities[myIndex];
        // 水组火组站定，风组靠近等待击退
        var windIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.风组, myIndex);
        if (windIndex >= 0)
        {
            P3Guide_DrawWindGuideVw(sa, windIndex, myPriVal, P3Guide__udmP3Param.真空波指路时间);
            return;
        }

        var waterIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.水组, myIndex);
        if (waterIndex >= 0)
        {
            P3Guide_DrawWaterFireGuideVw(sa, waterIndex, P3Guide__udmP3Param.真空波指路时间, true);
            return;
        }

        var fireIndex = P3Guide__udmP3Param.查询组序(P3Guide__udmP3Param.火组, myIndex);
        if (fireIndex >= 0)
        {
            P3Guide_DrawWaterFireGuideVw(sa, fireIndex, P3Guide__udmP3Param.真空波指路时间, false);
            return;
        }
    }

    private void P3Guide_DrawWindGuideVw(ScriptAccessory sa, int windIndex, int myPriVal, int destroyTime)
    {
        List<float> angleBias = [60, 20, -20, -60];
        var basePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, -1f);
        var guidePos = basePos.RotateAndExtend(P3Guide_CrystalBasePos, angleBias[windIndex].DegToRad(), 4f);
        guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.风水晶方位);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawWindGuideVw 风组指路", sa.Data.DefaultSafeColor);
        var needBack = P3Guide__udmP3Param.需要背对(myPriVal);
        var needBackStr = needBack ? "背对" : "面向";
        if (!phase3sub2_tankLimitBreakStrat)
            P3Guide_DrawFacingArrow(sa, 0, false, $"DrawWindGuideVw 面向辅助自身", destroyTime);
        var dp = sa.DrawLine(sa.Data.Me, P3Guide__udmP3Param.ObjectId_艾克斯迪司, 0, destroyTime, $"DrawWindGuideVw 与艾克斯迪司连线", (needBack ? 0 : 180f).DegToRad(), 1, 4.5f, sa.Data.DefaultSafeColor, draw: false);
        if (!phase3sub2_tankLimitBreakStrat)
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
        sa.TextInfo($"目标圈内 {needBackStr} 艾克斯迪司 击退", 4000);
        sa.TTS($"{needBackStr}Boss击退", 3);
    }

    private void P3Guide_DrawWaterFireGuideVw(ScriptAccessory sa, int groupIndex, int destroyTime, bool isWater)
    {
        List<float> angleBias = [20, 60];
        var basePos = P3Guide_CrystalBasePos.RotateAndExtend(P3Guide_Center, 0, -1f);
        var guidePos = basePos.RotateAndExtend(P3Guide_CrystalBasePos, (isWater ? -1 : 1) * angleBias[groupIndex].DegToRad(), 10f);
        guidePos = P3Guide__udmP3Param.基于水晶旋转(guidePos, P3Guide__udmP3Param.风水晶方位);
        sa.DrawGuidance(guidePos, 0, destroyTime, $"DrawWaterFireGuideVw 水组指路", sa.Data.DefaultSafeColor);
        sa.TextInfo($"防击退，然后与搭档分摊", 4000);
        sa.TTS($"防击退，然后与搭档分摊", 3);
    }

    private void P3Guide_执行真空波逃课指路逻辑(ScriptAccessory sa)
    {
        var myIndex = sa.GetMyIndex();
        // 根据 role 固定站位
        List<float> angleBias = [-60, 60, -20, 20, -20, 20, -60, 60];
        Vector3 bossPos = sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司).Position;
        var basePos = bossPos.RotateAndExtend(P3Guide_Center, 0, -3.8f);
        var guidePos = basePos.RotateAndExtend(bossPos, angleBias[myIndex].DegToRad());
        sa.DrawGuidance(guidePos, 0, P3Guide__udmP3Param.真空波指路时间, $"执行真空波逃课指路逻辑 指路", sa.Data.DefaultSafeColor);
        // 面向指示
        var myPriVal = P3Guide__pd.Priorities[myIndex];
        var needBack = P3Guide__udmP3Param.需要背对(myPriVal);
        var needBackStr = needBack ? "背对" : "面向";
        if (!phase3sub2_tankLimitBreakStrat)
            P3Guide_DrawFacingArrow(sa, 0, false, $"执行真空波逃课指路逻辑 面向辅助自身", P3Guide__udmP3Param.真空波指路时间);
        var dp = sa.DrawLine(sa.Data.Me, P3Guide__udmP3Param.ObjectId_艾克斯迪司, 0, P3Guide__udmP3Param.真空波指路时间, $"执行真空波逃课指路逻辑 面向辅助正确面向", needBack ? 180f.DegToRad() : 0, 1f, 4.5f, sa.Data.DefaultSafeColor, draw: false);
        if (!phase3sub2_tankLimitBreakStrat)
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, dp);
        sa.TextInfo($"目标圈内 {needBackStr} 艾克斯迪司 击退", 4000);
        sa.TTS($"{needBackStr}Boss击退", 3);
    }

    private void P3Guide_DrawStaticGuideLineVw(ScriptAccessory sa, int destroyTime)
    {
        var myIndex = sa.GetMyIndex();
        Vector3 bossPos = sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司).Position;
        var baseRadian = 180f.DegToRad() + bossPos.GetRadian(P3Guide_Center);
        List<float> biasDeg = [-20, 20, -60, 60];
        List<int> lineIdx = [2, 3, 0, 1, 0, 1, 2, 3];
        for (int i = 0; i < 4; i++)
        {
            var dp = sa.DrawLine(bossPos, 0, 0, destroyTime, $"DrawStaticGuideLineVw 指引线{i}", baseRadian + biasDeg[i].DegToRad(), 20f, 50f, sa.Data.DefaultSafeColor, draw: false);
            dp.Color = i == lineIdx[myIndex] ? sa.Data.DefaultSafeColor : sa.Data.DefaultDangerColor;
            DrawTools.Send(sa, DrawModeEnum.Default, DrawTypeEnum.Line, dp);
        }
    }

    // 究极冲击波的方位采集、麻将判定和指路统一使用灵视版。

    [ScriptMethod(name: "P3 · P3B_二运分P_地震", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50545"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3A_二运分P_地震(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__pd.Init(sa, "P3二运");
        P3Guide__pd.AddPriorities([1, 2, 3, 4, 5, 6, 7, 8]);
        P3Guide__udmP3Param.当前阶段 = 3200;
        sa.DebugMsg($"当前阶段为：P3 二运 地震 {P3Guide__udmP3Param.当前阶段}");
    }

    // 根据不同类的输入重载一次
    private (List<int> priority, string normalized) P3Guide_构筑指挥优先级字段(P3Guide_BhPriStgEnum prioritySetting)
    {
        var priorityText = prioritySetting switch
        {
            P3Guide_BhPriStgEnum.THD => "12345678",
            P3Guide_BhPriStgEnum.TDN => "12567834",
            P3Guide_BhPriStgEnum.美式T2泥3 => "56781234",
            _ => prioritySetting == P3Guide_BhPriStgEnum.HDT三麻取反 ? "437658120" : "43765812"
        };
        P3Guide__udmP3Param.混沌泥土最末 = prioritySetting == P3Guide_BhPriStgEnum.美式T2泥3;
        var roleIdxMap = new Dictionary<char, int>
        {
            ['1'] = 0,
            ['2'] = 1,
            ['3'] = 2,
            ['4'] = 3,
            ['5'] = 4,
            ['6'] = 5,
            ['7'] = 6,
            ['8'] = 7,
        };
        var priority = new int[8];
        for (var i = 0; i < 8; i++)
            // 数字表示队伍索引+1；字符串顺序即标点优先顺序。
            priority[roleIdxMap[priorityText[i]]] = i + 1;
        P3Guide__udmP3Param.黑洞三麻取反 = prioritySetting == P3Guide_BhPriStgEnum.HDT三麻取反;
        return (priority.ToList(), priorityText);
    }

    [ScriptMethod(name: "P3 · *P3B_黑洞、冰封期间双Boss透明", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47867)$"], userControl: true)]
    public void P3Guide_P3B_黑洞期间双Boss透明(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_SpecialMode)
            return;
        const uint 黑洞 = 47867;
        var obj1 = sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯);
        var obj2 = sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司);
        sa.AlphaModify(obj1, 0.3f);
        sa.AlphaModify(obj2, ev.ActionId == 黑洞 ? 0.75f : 0.3f);
    }

    [ScriptMethod(name: "P3 · *P3B_凯夫卡上桌透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(4784[67]|4785[235])$"], userControl: true)]
    public void P3Guide_P3B_凯夫卡上桌透明化(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (!P3Guide_SpecialMode)
                return;
            var runId = P3Guide__runId;
            var obj = sa.GetById(ev.SourceId);
            sa.AlphaModify(obj, 0.3f);
            await ScriptRuntime.Delay(sa, 10000);
            if (runId != P3Guide__runId)
                return;
            sa.AlphaModify(obj, 1f);
        });
    }

    [ScriptMethod(name: "P3 · *P3B_卡奥斯非技能期间透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47867|47869|47870)$"], userControl: true)]
    public void P3Guide_P3B_卡奥斯非技能期间透明化(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (!P3Guide_SpecialMode)
                return;
            if (P3Guide__udmP3Param.当前阶段 != 3200)
                return;
            const uint 诅咒敕令 = 47867;
            var awaitTime = ev.ActionId == 诅咒敕令 ? 5000 : 7500;
            var runId = P3Guide__runId;
            var obj = sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯);
            sa.AlphaModify(obj, 1f, currentAlpha => currentAlpha <= 0.8f);
            await ScriptRuntime.Delay(sa, awaitTime);
            if (runId != P3Guide__runId)
                return;
            sa.AlphaModify(obj, 0.5f, currentAlpha => currentAlpha >= 0.8f);
        });
    }

    [ScriptMethod(name: "P3 · *P3B_艾克斯迪司非技能期间透明化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47881)$"], userControl: true)]
    public void P3Guide_P3B_艾克斯迪司非技能期间透明化(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (!P3Guide_SpecialMode)
                return;
            if (P3Guide__udmP3Param.当前阶段 != 3200)
                return;
            var runId = P3Guide__runId;
            var obj = sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司);
            sa.AlphaModify(obj, 1f, currentAlpha => currentAlpha <= 0.8f);
            await ScriptRuntime.Delay(sa, 5000);
            if (runId != P3Guide__runId)
                return;
            sa.AlphaModify(obj, 0.75f, currentAlpha => currentAlpha >= 0.8f);
        });
    }

    [ScriptMethod(name: "P3 · P3B_地震后拉回场中提示", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:50545"], userControl: true, suppress: 10000)]
    public void P3Guide_P3B_地震后拉回场中提示(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (sa.GetMyIndex() > 1)
            return;
        sa.DrawGuidance(P3Guide_Center, 0, 3000, $"P3B_地震后拉回场中", sa.Data.DefaultSafeColor);
        sa.TextInfo($"将 双BOSS 拉回场中", 3000);
        sa.TTS($"将双BOSS拉回场中", 3);
    }

    [ScriptMethod(name: "P3 · P3B_响亮亮耳光范围与指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(4784[67])$"], userControl: true)]
    public void P3Guide_P3B_响亮亮耳光范围与指路(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3200)
            return;
        const uint 右手接分摊 = 47846;
        const uint 左手接职能 = 47847;
        var aid = ev.ActionId;
        var actionStr = aid switch
        {
            右手接分摊 => "右手接分摊",
            左手接职能 => "左手接职能",
        };
        var isStack = aid == 右手接分摊;
        P3Guide__udmP3Param.凯夫卡方位 = P3Guide__udmP3Param.巨大凯夫卡方位获取(sa, true);
        var(attackRegion, safeRegion) = P3Guide__udmP3Param.巨大凯夫卡半场刀方向(sa, aid == 右手接分摊);
        var biasCenter = (P3Guide_Center - new Vector3(0, 0, 3.8f)).RotateAndExtend(P3Guide_Center, -45f.DegToRad() * safeRegion);
        // 画分摊或职能线
        List<float> biasDeg = [0, -45f, 45f]; // H T D
        var lineCount = isStack ? 1 : 3;
        var myRole = sa.GetMyIndex() switch
        {
            0 or 1 => 1,
            2 or 3 => 0,
            _ => 2
        };
        for (int i = 0; i < lineCount; i++)
        {
            var guidePos = biasCenter.RotateAndExtend(P3Guide_Center, biasDeg[i].DegToRad(), 3.5f);
            var dp = sa.DrawLine(P3Guide_Center, guidePos, 0, 8000, $"响亮亮耳光 指引线{i}", 0, 20f, 50f, sa.Data.DefaultSafeColor, draw: false);
            dp.Color = i switch
            {
                0 => new Vector4(0.1f, 1f, 0.1f, 1), // Healer
                1 => new Vector4(0.1f, 0.1f, 1f, 1), // Tank
                2 => new Vector4(1f, 0.1f, 0.1f, 1), // DPS
            };
            DrawTools.Send(sa, DrawModeEnum.Default, DrawTypeEnum.Line, dp);
            if (myRole == i || isStack)
                sa.DrawGuidance(guidePos, 0, 8000, $"响亮亮耳光 指路", sa.Data.DefaultSafeColor);
        }

        sa.DebugMsg($"{actionStr}");
        sa.TextInfo($"响亮亮耳光 {actionStr}", 3000);
        sa.TTS($"{actionStr}", 3);
    }

    [ScriptMethod(name: "P3 · P3B_白洞抬血提示", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(48486)$"], userControl: true)]
    public void P3Guide_P3B_白洞抬血提示(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (sa.GetMyIndex()is not 2 and not 3)
            return;
        sa.TextInfo($"抬满全队！", 3000, true);
        sa.TTS($"抬满全队", 3);
    }

    [ScriptMethod(name: "P3 · P3B_追踪巨大凯夫卡", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:7748", "SourceDataId:19504"], userControl: true)]
    public void P3Guide_P3B_追踪巨大凯夫卡(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3200)
            return;
        var region = P3Guide__udmP3Param.巨大凯夫卡方位获取(sa, false);
        var kefkaPos = new Vector3(100, 0, 120);
        kefkaPos = kefkaPos.RotateAndExtend(P3Guide_Center, region * 45f.DegToRad());
        var color = new Vector4(0.1f, 1f, 1f, 1f);
        sa.DrawConnection(sa.Data.Me, kefkaPos, 0, 3000, $"跟踪巨大凯夫卡", color);
        sa.TextInfo($"凯夫卡重新出现了！", 1000);
    }

    [ScriptMethod(name: "P3 · P3B1_状态添加记录", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(300[456]|1604)$", "SourceId:E0000000"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B_状态添加(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3200)
            return;
        const uint 第一目标 = 3004;
        const uint 第二目标 = 3005;
        const uint 第三目标 = 3006;
        const uint 混沌之泥土 = 1604;
        lock (P3Guide__pdCaptain)
        {
            if (!P3Guide__udmP3Param.获得过第一个黑洞状态)
            {
                P3Guide__pdCaptain.Init(sa, "P3二运指挥");
                var(priority, _) = P3Guide_构筑指挥优先级字段(P3Guide_BhMarkPriority);
                P3Guide__pdCaptain.AddPriorities(priority);
                P3Guide__udmP3Param.获得过第一个黑洞状态 = true;
            }

            var statusId = ev.StatusId;
            var playerIdx = sa.GetPlayerIdIndex((uint)ev.TargetId);
            var priVal = ev.StatusId switch
            {
                第一目标 => 100,
                第二目标 => 200,
                第三目标 => 300,
                混沌之泥土 => P3Guide__udmP3Param.混沌泥土最末 ? 10 : 0,
                _ => 0
            };
            P3Guide__pdCaptain.AddPriority(playerIdx, priVal);
            P3Guide__udmP3Param.二运状态记录次数++;
            sa.DebugMsg($"记录到状态 {statusId} / {priVal} 于角色 {P3Guide_Role[playerIdx]}");
            if (P3Guide__udmP3Param.二运状态记录完毕())
                P3Guide__udmP3Param.二运状态记录.Set();
        }
    }

    [ScriptMethod(name: "P3 · P3B1_二运黑洞指挥标点", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(300[456])$", "SourceId:E0000000"], suppress: 10000, userControl: P3Guide_Debugging)]
    public void P3Guide_P3B1_二运黑洞指挥标点(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_P3B1CaptainMode)
            return;
        if (P3Guide__udmP3Param.当前阶段 != 3200)
            return;
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.二运状态记录, 2000))
            P3Guide_补齐黑洞状态优先级(sa);
        sa.DebugMsg($"进入指挥标点");
        sa.DebugMsg(P3Guide__pdCaptain.ShowPriorities());
        for (int i = 0; i < 8; i++)
        {
            var kvp = P3Guide__pdCaptain.SelectSpecificPriorityIndex(i);
            var marker = P3Guide_GetMarkTypeByRankBh(i, P3Guide__udmP3Param.黑洞三麻取反);
            sa.MarkPlayerByIdx(kvp.Key, marker, localString: P3Guide_Debugging);
            sa.DebugMsg($"给 {sa.GetPlayerJobByIndex(kvp.Key)} 标 {marker}");
            if (P3Guide_P3B1CaptainModeDevHelper)
                sa.Method.SendChat($"/e 可达鸭明目张胆地把 {marker} 标给了 {sa.GetPlayerJobByIndex(kvp.Key)}");
        }

        P3Guide__udmP3Param.二运状态记录.Reset();
    }

    private void P3Guide_补齐黑洞状态优先级(ScriptAccessory sa)
    {
        // 通过修改 _pdCaptain 的值，伪造 Buff 出现在倒下的队友身上
        var count_1 = 0;
        var count_2 = 0;
        var count_3 = 0;
        List<int> noBuffIdx = [];
        foreach (var kvp in P3Guide__pdCaptain.Priorities)
        {
            if (kvp.Value >= 300)
                count_3++;
            else if (kvp.Value >= 200)
                count_2++;
            else if (kvp.Value >= 100)
                count_1++;
            else
            {
                noBuffIdx.Add(kvp.Key);
                sa.DebugMsg($"检测到 {sa.GetPlayerJobByIndex(kvp.Key)} 没有获得状态");
            }
        }

        for (int i = 0; i < noBuffIdx.Count; i++)
        {
            var addVal = P3Guide_输出补救模式优先级增加值(count_1, count_2, count_3);
            if (addVal == 300)
                count_3++;
            else if (addVal == 200)
                count_2++;
            else if (addVal == 100)
                count_1++;
            else
            {
                sa.DebugMsg($"输出补救模式优先级增加值 输入统计值错误 {count_1} {count_2} {count_3}");
                continue;
            }

            P3Guide__pdCaptain.Priorities[noBuffIdx[i]] += addVal;
            sa.DebugMsg($"黑洞状态添加补救 令 {sa.GetPlayerJobByIndex(noBuffIdx[i])} 被点麻将 {addVal / 10}");
        }
    }

    private int P3Guide_输出补救模式优先级增加值(int count_1, int count_2, int count_3)
    {
        if (count_1 < 3)
            return 100;
        if (count_2 < 3)
            return 200;
        if (count_3 < 2)
            return 300;
        return 0;
    }

    private MarkType P3Guide_GetMarkTypeByRankBh(int rank, bool reverseThirdMarker)
    {
        return rank switch
        {
            0 => MarkType.Attack1,
            1 => MarkType.Attack2,
            2 => MarkType.Attack3,
            3 => MarkType.Bind1,
            4 => MarkType.Bind2,
            5 => MarkType.Bind3,
            6 => reverseThirdMarker ? MarkType.Stop2 : MarkType.Stop1,
            _ => reverseThirdMarker ? MarkType.Stop1 : MarkType.Stop2
        };
    }

    [ScriptMethod(name: "P3 · P3B1_获得二运黑洞标点", eventType: EventTypeEnum.Marker, eventCondition: ["Operate:Add", "Id:regex:^(0[1236789]|10)$"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B1_获得二运黑洞标点(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        // 取攻击123、锁链123、禁止12
        if (P3Guide__udmP3Param.当前阶段 != 3200)
            return;
        lock (P3Guide__pd)
        {
            if (P3Guide__udmP3Param.黑洞已出现)
                return;
            var mark = ev.Id0();
            var tidx = sa.GetPlayerIdIndex((uint)ev.TargetId);
            if (tidx < 0)
                return;
            var targetJob = sa.GetPlayerJobByIndex(tidx);
            var pdVal = mark switch
            {
                0x01 => 110, // 攻击1
                0x02 => 120, // 攻击2
                0x03 => 130, // 攻击3
                0x06 => 210, // 锁链1
                0x07 => 220, // 锁链2
                0x08 => 230, // 锁链3
                0x09 => 310, // 禁止1
                0x10 => 320, // 禁止2
                _ => 0
            };
            P3Guide__pd.Priorities[tidx] = (tidx + 1) + pdVal;
            sa.DebugMsg($"{targetJob} 被标 {mark} == {P3Guide__pd.Priorities[tidx]}");
        }
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞轮数增加", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: P3Guide_Debugging, suppress: 5000)]
    public void P3Guide_P3B1_黑洞轮数增加(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide__udmP3Param.黑洞已出现)
        {
            P3Guide__udmP3Param.黑洞已出现 = true;
            sa.DebugMsg($"头标记录完毕");
            sa.DebugMsg($"{P3Guide__pd.ShowPriorities()}");
        }

        P3Guide__udmP3Param.黑洞字典.Clear();
        P3Guide__udmP3Param.黑洞轮数++;
        sa.DebugMsg($"当前阶段 {P3Guide__udmP3Param.当前阶段}，清除黑洞字典 {P3Guide__udmP3Param.黑洞字典.Count}");
        P3Guide__udmP3Param.黑洞轮数增加完毕.Set();
    }

    [ScriptMethod(name: "P3 · P3B1_凯夫卡方位获取", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: P3Guide_Debugging, suppress: 5000)]
    public void P3Guide_P3B1_凯夫卡方位获取(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.凯夫卡方位 = P3Guide__udmP3Param.巨大凯夫卡方位获取(sa, true);
        P3Guide__udmP3Param.凯夫卡方位获取完毕.Set();
    }

    [ScriptMethod(name: "P3 · P3B1_外黑洞获取", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B1_外黑洞获取(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.黑洞轮数增加完毕, 2000))
            return;
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.凯夫卡方位获取完毕, 2000))
            return;
        lock (P3Guide__pd)
        {
            var sid = ev.SourceId;
            var obj = sa.GetById(sid);
            if (obj == null)
                return;
            var pos = obj.Position;
            // 黑洞距离场中 17
            if (Vector3.Distance(pos, P3Guide_Center) < 16.5f)
                return;
            // A顺计数
            var region = pos.GetRadian(P3Guide_Center).RadianToRegion(8, 4, isDiagDiv: true, isCw: true) % 8;
            var relativeRegion = (region + 8 - P3Guide__udmP3Param.凯夫卡方位) % 8;
            P3Guide__udmP3Param.黑洞字典.TryAdd(sid, (round: P3Guide__udmP3Param.黑洞轮数, region: region, relativeRegion: relativeRegion, hasTether: false));
            var count = P3Guide__udmP3Param.黑洞字典.Count;
            sa.DebugMsg($"获取到方位 {region} 相对方位 {relativeRegion} 的黑洞 #{count}");
            if (P3Guide__udmP3Param.黑洞字典.Count < 3)
                return;
            // 判断是否有线
            uint tetherId = 0x54;
            foreach (var 黑洞 in P3Guide__udmP3Param.黑洞字典.ToList())
            {
                var bc = sa.GetById(黑洞.Key);
                if (bc == null)
                    continue;
                var valueTuple = P3Guide__udmP3Param.黑洞字典[黑洞.Key];
                var tetherCount = sa.GetTetherSource((IBattleChara)bc, tetherId).Count;
                valueTuple.hasTether = tetherCount > 0;
                P3Guide__udmP3Param.黑洞字典[黑洞.Key] = valueTuple;
                sa.DebugMsg($"方位 {黑洞.Value.region} 相对方位 {黑洞.Value.relativeRegion} 的黑洞 0x{bc.GameObjectId:X8} {(tetherCount > 0 ? "有" : "没")}线");
            }

            P3Guide_排序黑洞字典();
            P3Guide__udmP3Param.外黑洞获取完毕.Set();
            P3Guide__udmP3Param.黑洞轮数增加完毕.Reset();
            P3Guide__udmP3Param.凯夫卡方位获取完毕.Reset();
        }
    }

    [ScriptMethod(name: "P3 · P3B1_接线任务准备_每轮初始", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: P3Guide_Debugging, suppress: 5000)]
    public void P3Guide_P3B1_接线任务准备_每轮初始(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.外黑洞获取完毕, 2000))
            return;
        lock (P3Guide__udmP3Param)
            P3Guide__udmP3Param.黑洞接线任务准备.Reset();
        P3Guide_清理接线Framework(sa);
        P3Guide__udmP3Param.玩家正在接线 = false;
        // 第一轮黑洞起始，攻击1
        // 第二轮黑洞起始，攻击1，攻击2，攻击3
        // 第三轮黑洞起始，锁链1，锁链2，锁链3
        // 第四轮黑洞起始，禁止1，禁止2
        var currentTasks = P3Guide_获取本轮黑洞接线任务(sa, P3Guide__udmP3Param.黑洞轮数, P3Guide__udmP3Param.黑洞喷射轮数);
        lock (P3Guide__udmP3Param)
        {
            P3Guide__udmP3Param.当前黑洞接线任务 = currentTasks;
            P3Guide__udmP3Param.黑洞接线任务版本++;
            P3Guide__udmP3Param.外黑洞获取完毕.Reset();
            P3Guide__udmP3Param.黑洞接线任务准备.Set();
        }
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线指引线_每轮初始", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: true, suppress: 5000)]
    public void P3Guide_P3B1_黑洞接线范围绘图_每轮初始(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线范围绘图已消费版本, "P3B1_黑洞接线范围绘图_每轮初始", out var tasks))
            return;
        foreach (var task in tasks)
            P3Guide_绘制黑洞接线范围(sa, task);
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线TTS_每轮初始", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: true, suppress: 5000)]
    public void P3Guide_P3B1_黑洞接线TTS_每轮初始(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线TTS已消费版本, "P3B1_黑洞接线TTS_每轮初始", out var tasks))
            return;
        bool ttsHinted = false;
        foreach (var task in tasks)
            ttsHinted |= P3Guide_播报黑洞接线TTS(sa, task.playerIdx, ttsHinted);
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线指路_每轮初始", eventType: EventTypeEnum.AddCombatant, eventCondition: ["DataId:19512"], userControl: true, suppress: 5000)]
    public void P3Guide_P3B1_黑洞接线指路_每轮初始(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线指路已消费版本, "P3B1_黑洞接线指路_每轮初始", out var tasks))
            return;
        if (P3Guide__udmP3Param.黑洞喷射轮数 >= 10)
            return;
        foreach (var task in tasks)
            P3Guide_挂载玩家向黑洞方位接线指路(sa, task);
        P3Guide_执行接线Framework(sa, tasks);
    }

    [ScriptMethod(name: "P3 · P3B1_接线任务准备_中途", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47868", "TargetIndex:1"], userControl: P3Guide_Debugging, suppress: 2500)]
    public void P3Guide_P3B1_接线任务准备_中途(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        lock (P3Guide__udmP3Param)
            P3Guide__udmP3Param.黑洞接线任务准备.Reset();
        // 删掉上一轮的连线
        P3Guide_清理接线Framework(sa);
        sa.Method.RemoveDraw($"绘制黑洞接线 R{P3Guide__udmP3Param.黑洞轮数} T{P3Guide__udmP3Param.黑洞喷射轮数}.*");
        P3Guide__udmP3Param.黑洞喷射轮数++;
        if (P3Guide__udmP3Param.黑洞轮数 is 1 or 4)
        {
            P3Guide_翻转黑洞有线状态();
            P3Guide_排序黑洞字典();
        }

        var currentTasks = P3Guide_获取本轮黑洞接线任务(sa, P3Guide__udmP3Param.黑洞轮数, P3Guide__udmP3Param.黑洞喷射轮数);
        lock (P3Guide__udmP3Param)
        {
            P3Guide__udmP3Param.当前黑洞接线任务 = currentTasks;
            P3Guide__udmP3Param.黑洞接线任务版本++;
            P3Guide__udmP3Param.黑洞接线任务准备.Set();
        }
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线指引线_中途", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47868", "TargetIndex:1"], userControl: true, suppress: 2500)]
    public void P3Guide_P3B1_黑洞接线范围绘图_中途(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线范围绘图已消费版本, "P3B1_黑洞接线范围绘图_中途", out var tasks))
            return;
        foreach (var task in tasks)
            P3Guide_绘制黑洞接线范围(sa, task);
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线TTS_中途", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47868", "TargetIndex:1"], userControl: true, suppress: 2500)]
    public void P3Guide_P3B1_黑洞接线TTS_中途(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线TTS已消费版本, "P3B1_黑洞接线TTS_中途", out var tasks))
            return;
        bool ttsHinted = false;
        foreach (var task in tasks)
            ttsHinted |= P3Guide_播报黑洞接线TTS(sa, task.playerIdx, ttsHinted);
        if (ttsHinted || !P3Guide__udmP3Param.玩家正在接线)
            return;
        P3Guide__udmP3Param.玩家正在接线 = false;
        sa.TextInfo($"回到人群", 2000);
        sa.TTS($"回到人群", 3);
    }

    [ScriptMethod(name: "P3 · P3B1_黑洞接线指路_中途", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47868", "TargetIndex:1"], userControl: true, suppress: 2500)]
    public void P3Guide_P3B1_黑洞接线指路_中途(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (!P3Guide_等待黑洞接线任务(sa, ref P3Guide__udmP3Param.黑洞接线指路已消费版本, "P3B1_黑洞接线指路_中途", out var tasks))
            return;
        if (P3Guide__udmP3Param.黑洞喷射轮数 >= 10)
            return;
        foreach (var task in tasks)
            P3Guide_挂载玩家向黑洞方位接线指路(sa, task);
        P3Guide_执行接线Framework(sa, tasks);
    }

    private bool P3Guide_播报黑洞接线TTS(ScriptAccessory sa, int playerIdx, bool ttsHinted)
    {
        var myIndex = sa.GetMyIndex();
        if (playerIdx == myIndex)
        {
            if (ttsHinted)
                return true;
            sa.TextInfo($"去接线", 2000);
            sa.TTS($"去接线", 3);
            P3Guide__udmP3Param.玩家正在接线 = true;
            return true;
        }

        return false;
    }

    private bool P3Guide_等待黑洞接线任务(ScriptAccessory sa, ref int consumedVersion, string caller, out List<(int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name)> tasks)
    {
        tasks = [];
        for (var i = 0; i < 40; i++)
        {
            if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.黑洞接线任务准备, 50))
                continue;
            lock (P3Guide__udmP3Param)
            {
                if (P3Guide__udmP3Param.黑洞接线任务版本 <= consumedVersion)
                {
                    P3Guide__udmP3Param.黑洞接线任务准备.Reset();
                    continue;
                }

                consumedVersion = P3Guide__udmP3Param.黑洞接线任务版本;
                tasks = P3Guide__udmP3Param.当前黑洞接线任务.ToList();
                return true;
            }
        }

        sa.DebugMsg($"等待黑洞接线任务超时");
        return false;
    }

    private void P3Guide_翻转黑洞有线状态()
    {
        foreach (var 黑洞 in P3Guide__udmP3Param.黑洞字典.ToList())
        {
            var valueTuple = 黑洞.Value;
            valueTuple.hasTether = !valueTuple.hasTether;
            P3Guide__udmP3Param.黑洞字典[黑洞.Key] = valueTuple;
        }
    }

    private void P3Guide_排序黑洞字典()
    {
        P3Guide__udmP3Param.黑洞字典 = P3Guide__udmP3Param.黑洞字典.OrderByDescending(kvp => kvp.Value.hasTether).ThenBy(kvp => kvp.Value.relativeRegion).ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }

    private List<int> P3Guide_筛选本轮接线玩家(ScriptAccessory sa, int bhRound, int bhEffectRound)
    {
        List<int> markFeatureList;
        if (P3Guide_BhStg == P3Guide_BhStgEnum.一人一根线)
            markFeatureList = (bhRound, bhEffectRound) switch
            {
                (1, 0) => [110],
                (1, 1) => [110, 120],
                (2, 2) => [110, 120, 130],
                (2, 3) => [210, 120, 130],
                (2, 4) => [210, 220, 130],
                (3, 5) => [210, 220, 230],
                (3, 6) => [310, 220, 230],
                (3, 7) => [310, 320, 230],
                (4, 8) => [310, 320],
                (4, 9) => [320],
                (1, 2) or (2, 5) or (3, 8) or (4, 10) => [],
                _ => []
            };
        else
            markFeatureList = (bhRound, bhEffectRound) switch
            {
                (1, 0) => [120],
                (1, 1) => [110, 110],
                (2, 2) => [110, 120, 130],
                (2, 3) => [210, 120, 130],
                (2, 4) => [210, 220, 130],
                (3, 5) => [210, 220, 230],
                (3, 6) => [310, 220, 230],
                (3, 7) => [310, 320, 230],
                (4, 8) => [320, 320],
                (4, 9) => [310],
                (1, 2) or (2, 5) or (3, 8) or (4, 10) => [],
                _ => []
            };
        var isKnownNoop = (bhRound, bhEffectRound)is (1, 2) or (2, 5) or (3, 8) or (4, 10);
        if (markFeatureList.Count == 0 && !isKnownNoop)
        {
            sa.DebugMsg($"输入值错误 ({bhRound} {bhEffectRound})");
        }

        return markFeatureList;
    }

    private KeyValuePair<int, int> P3Guide_按黑洞头标特征找玩家(ScriptAccessory sa, int markFeature)
    {
        var matchedPlayers = P3Guide__pd.Priorities.Where(kvp => kvp.Value / 10 * 10 == markFeature).OrderBy(kvp => kvp.Value).ToList();
        if (matchedPlayers.Count == 0)
            return new KeyValuePair<int, int>(-1, 0);
        var myIndex = sa.GetMyIndex();
        var myIndexInMatchedPlayersList = matchedPlayers.FindIndex(kvp => kvp.Key == myIndex);
        return myIndexInMatchedPlayersList >= 0 ? matchedPlayers[myIndexInMatchedPlayersList] : matchedPlayers[0];
    }

    private List<(int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name)> P3Guide_获取本轮黑洞接线任务(ScriptAccessory sa, int bhRound, int bhEffectRound)
    {
        var markFeatureList = P3Guide_筛选本轮接线玩家(sa, bhRound, bhEffectRound);
        var tasks = new List<(int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name)>();
        for (int i = 0; i < markFeatureList.Count; i++)
        {
            var markFeature = markFeatureList[i];
            // 黑洞字典已在生成时排好序
            var bh = P3Guide__udmP3Param.黑洞字典.ElementAt(i);
            var blackHoles = new List<ulong>
            {
                bh.Key
            };
            var realRegions = new List<int>
            {
                bh.Value.region
            };
            var player = P3Guide_按黑洞头标特征找玩家(sa, markFeature);
            if (player.Key < 0)
            {
                sa.DebugMsg($"未找到头标特征 {markFeature} 对应玩家");
                continue;
            }

            if (i + 1 < markFeatureList.Count && markFeatureList[i + 1] == markFeatureList[i])
            {
                var bh2 = P3Guide__udmP3Param.黑洞字典.ElementAt(i + 1);
                blackHoles.Add(bh2.Key);
                realRegions.Add(bh2.Value.region);
                i++;
            }

            var regionStr = string.Join(",", realRegions);
            var taskName = $"R{bhRound} T{bhEffectRound} {player.Key} {regionStr}";
            tasks.Add((player.Key, realRegions, blackHoles, taskName));
            sa.DebugMsg($"{taskName} | 玩家 {sa.GetPlayerJobByIndex(player.Key)}({player.Key}) | 特征 {markFeature} | 方位 {regionStr} | 黑洞 {string.Join(",", blackHoles.Select(x => x.ToString("X8")))}");
        }

        sa.DebugMsg($"R{bhRound} T{bhEffectRound} 共 {tasks.Count} 个任务");
        return tasks;
    }

    private bool P3Guide_黑洞接线任务属于自己(ScriptAccessory sa, (int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name) task)
    {
        return P3Guide_Debugging || sa.GetMyIndex() == task.playerIdx;
    }

    private void P3Guide_绘制黑洞接线范围(ScriptAccessory sa, (int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name) task)
    {
        if (!P3Guide_黑洞接线任务属于自己(sa, task))
            return;
        var color = P3Guide_BhConnLineColor.V4;
        for (int i = 0; i < task.blackHoles.Count; i++)
        {
            var dp = sa.DrawLine(task.blackHoles[i], 0, 0, 7000, $"绘制黑洞接线 {task.name} L{task.realRegions[i]}", 0, 1, 40, color, byY: true, draw: false);
            dp.TargetResolvePattern = PositionResolvePatternEnum.TetherTarget;
            DrawTools.Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Line, dp);
        }

        sa.DebugMsg($"{sa.GetPlayerJobByIndex(task.playerIdx)} 接真实方位 {string.Join(",", task.realRegions)} 的黑洞");
    }

    private void P3Guide_挂载玩家向黑洞方位接线指路(ScriptAccessory sa, (int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name) task)
    {
        if (!P3Guide_黑洞接线任务属于自己(sa, task))
            return;
        var guidePos = task.realRegions.Count == 1 ? P3Guide_计算黑洞顺时针侧指路点(task.realRegions[0]) : P3Guide_计算两黑洞之间指路点(task.realRegions[0], task.realRegions[1]);
        P3Guide_挂载接线Framework(sa, guidePos, task);
        sa.DebugMsg($"{sa.GetPlayerJobByIndex(task.playerIdx)} 接真实方位 {string.Join(",", task.realRegions)} 的黑洞");
    }

    private void P3Guide_挂载接线Framework(ScriptAccessory sa, Vector3 guidePos, (int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name) task)
    {
        // task
        // -- playerIdx：需接线的玩家
        // -- realRegions：需接线黑洞所在方位
        // -- blackHoles：需接线黑洞 ObjId
        // -- name：任务名称 $"R{bhRound} T{bhEffectRound} {player.Key} {regionStr}
        // ---- bhRound：黑洞轮数
        // ---- bhEffectRound：黑洞喷射轮数
        // ---- player.Key：同 playerIdx
        // ---- regionStr：需接线黑洞所在方位的集合，即 realRegions 的 Join
        // 绘图指路条件：task.blackHoles 中的黑洞产生的线都被接到
        // 每有一根线，需一个 fwElement 进行控制
        // fwElement
        // -- Name：Framework 的 Name，计划用 {player.Key} {blackHoles[i]}
        // -- PlayerIndex：需接线 Player 的 Index
        // -- BlackHoleId：需接线的黑洞源
        // -- PlayerObjId：需接线 Player 的 ObjectId
        // -- FwHandle：用于挂载 sa.Method.RegistFrameworkUpdateAction(Action)
        // -- Tethered：若成功接上线则为 true
        // -- GuidePos：接到线/接全线后的指路位置
        // List 中一个 Framework 去控制每个黑洞
        // 外部一个 Framework 检查 List 中的元素是否都是 tethered，然后画指路线
        for (int i = 0; i < task.blackHoles.Count; i++)
        {
            ulong playerObjId = sa.Data.PartyList[task.playerIdx];
            bool tethered = false;
            var fwElement = new 接线Framework元素
            {
                Name = $"{task.playerIdx} {task.blackHoles[i]}",
                TaskName = task.name,
                PlayerIndex = task.playerIdx,
                BlackHoleId = task.blackHoles[i],
                PlayerObjId = playerObjId,
                Tethered = tethered,
                FwHandle = "",
                GuidePos = guidePos
            };
            P3Guide__udmP3Param.接线FrameworkList.Add(fwElement);
            sa.DebugMsg($"{fwElement.TaskName} | {sa.GetPlayerJobByIndex(fwElement.PlayerIndex)}({fwElement.PlayerIndex}) 玩家 {fwElement.PlayerObjId:X8} | 黑洞 {fwElement.BlackHoleId:X8} | 真实方位 {task.realRegions[i]} | 元素 {fwElement.Name}");
        }
    }

    private void P3Guide_执行接线Framework(ScriptAccessory sa, List<(int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name)> tasks)
    {
        // 筛选出本轮相关的线元素
        List<接线Framework元素> 当前接线任务Fws = P3Guide__udmP3Param.接线FrameworkList.ToList();
        if (当前接线任务Fws.Count == 0)
            return;
        sa.DebugMsg($"本轮任务 {tasks.Count} 个，接线元素 {当前接线任务Fws.Count} 个：{string.Join(" | ", tasks.Select(task => $"{task.name}:{task.blackHoles.Count}"))}");
        Dictionary<string, bool> 去站位指路绘制状态 = tasks.ToDictionary(task => task.name, _ => false);
        Dictionary<string, bool> 上一次任务接线完成状态 = tasks.ToDictionary(task => task.name, _ => false);
        string 去站位指路绘图名(string taskName) => $"绘制黑洞接线 {taskName} G去站位";
        P3Guide__udmP3Param.当前接线任务Framework = sa.Method.RegistFrameworkUpdateAction(Action);
        void Action()
        {
            foreach (var fw in 当前接线任务Fws)
            {
                var bh = sa.GetById(fw.BlackHoleId);
                if (bh == null)
                {
                    if (fw.上一次黑洞存在状态)
                    {
                        sa.DebugMsg($"{fw.TaskName} | {fw.Name} 黑洞 {fw.BlackHoleId:X8} 当前取不到");
                        fw.上一次黑洞存在状态 = false;
                    }

                    continue;
                }

                if (!fw.上一次黑洞存在状态)
                {
                    sa.DebugMsg($"{fw.TaskName} | {fw.Name} 黑洞 {fw.BlackHoleId:X8} 已重新取到");
                    fw.上一次黑洞存在状态 = true;
                }

                var 当前接线目标 = sa.GetTetherSource((IBattleChara)bh, 0x54);
                var 当前接线目标列表 = string.Join(",", 当前接线目标.Select(x => x.ToString("X8")));
                if (当前接线目标列表 != fw.上一次接线目标列表)
                {
                    var 当前接线目标Job列表 = string.Join(",", 当前接线目标.Select(x => sa.GetPlayerJobById((uint)x)));
                    sa.DebugMsg($"{fw.TaskName} | {fw.Name} 线目标变化：{(当前接线目标列表 == "" ? "无" : 当前接线目标列表)} | {当前接线目标Job列表}");
                    fw.上一次接线目标列表 = 当前接线目标列表;
                }

                var 刚才已接到线 = fw.Tethered;
                var 当前已接到线 = 当前接线目标.Contains(fw.PlayerObjId);
                fw.Tethered = 当前已接到线;
                if (当前已接到线)
                {
                    // 如果接到线了，就不需要画去接这根线的指路，清空上一次去接线的相关绘图。
                    if (!fw.去接线指路已绘制 && 刚才已接到线)
                        continue;
                    if (fw.上一次去接线指路绘图名 != "")
                        sa.Method.RemoveDraw(fw.上一次去接线指路绘图名);
                    sa.DebugMsg($"{fw.TaskName} | {fw.Name} 接到线了，目标 {fw.PlayerObjId:X8}/{sa.GetPlayerJobByIndex(fw.PlayerIndex)}");
                    fw.去接线指路已绘制 = false;
                    fw.上一次接线目标 = 0;
                    fw.上一次去接线指路绘图名 = "";
                    continue;
                }

                if (当前接线目标.Count != 1)
                {
                    // 如果这根线没有处在“明确连到一个玩家”的状态（没有玩家给你连了），则清空“去接线”与“去站位”绘图
                    if (去站位指路绘制状态.GetValueOrDefault(fw.TaskName))
                    {
                        sa.Method.RemoveDraw(去站位指路绘图名(fw.TaskName));
                        去站位指路绘制状态[fw.TaskName] = false;
                        sa.DebugMsg($"{fw.TaskName} | {fw.Name} 线目标数量 {当前接线目标.Count}，移除去站位指路");
                    }

                    if (!fw.去接线指路已绘制)
                        continue;
                    if (fw.上一次去接线指路绘图名 != "")
                        sa.Method.RemoveDraw(fw.上一次去接线指路绘图名);
                    sa.DebugMsg($"{fw.TaskName} | {fw.Name} 线目标数量 {当前接线目标.Count}，移除去接线指路");
                    fw.去接线指路已绘制 = false;
                    fw.上一次接线目标 = 0;
                    fw.上一次去接线指路绘图名 = "";
                    continue;
                }

                // 如果这根线连着错误的玩家
                var 当前接线目标ObjId = 当前接线目标[0];
                if (fw.去接线指路已绘制 && 当前接线目标ObjId == fw.上一次接线目标)
                    continue;
                if (去站位指路绘制状态.GetValueOrDefault(fw.TaskName))
                {
                    sa.Method.RemoveDraw(去站位指路绘图名(fw.TaskName));
                    去站位指路绘制状态[fw.TaskName] = false;
                    sa.DebugMsg($"{fw.TaskName} | {fw.Name} 线被错误目标 {当前接线目标ObjId:X8}/{sa.GetPlayerJobById((uint)当前接线目标ObjId)} 接到，移除去站位指路");
                }

                if (fw.上一次去接线指路绘图名 != "")
                    sa.Method.RemoveDraw(fw.上一次去接线指路绘图名);
                // 顺利来到这里：当前没接到线，黑洞明确有线连着玩家，这根线连着错误的玩家
                var 当前去接线指路绘图名 = $"{fw.去接线指路绘图名前缀} {当前接线目标ObjId:X8}";
                sa.DebugMsg($"{fw.TaskName} | {fw.Name} 快去接线：{sa.GetPlayerJobByIndex(fw.PlayerIndex)}({fw.PlayerObjId:X8}) -> {sa.GetPlayerJobById((uint)当前接线目标ObjId)}({当前接线目标ObjId:X8})");
                sa.DrawGuidance(fw.PlayerObjId, 当前接线目标ObjId, 0, 7000, 当前去接线指路绘图名, sa.Data.DefaultSafeColor);
                fw.去接线指路已绘制 = true;
                fw.上一次接线目标 = 当前接线目标ObjId;
                fw.上一次去接线指路绘图名 = 当前去接线指路绘图名;
            }

            foreach (var taskFws in 当前接线任务Fws.GroupBy(fw => fw.TaskName))
            {
                // 使用 groupby 将所有线元素进行分组，若一人接两根，会有 R1 T1 5 0,2 这种同名 TaskName 的情况
                var taskName = taskFws.Key;
                var allTethered = taskFws.All(fw => fw.Tethered);
                if (allTethered != 上一次任务接线完成状态.GetValueOrDefault(taskName))
                {
                    sa.DebugMsg($"{taskName} 接线完成状态变化：{allTethered} | {string.Join(",", taskFws.Select(fw => $"{fw.Name}={fw.Tethered}"))}");
                    上一次任务接线完成状态[taskName] = allTethered;
                }

                if (!allTethered)
                {
                    if (!去站位指路绘制状态.GetValueOrDefault(taskName))
                        continue;
                    sa.Method.RemoveDraw(去站位指路绘图名(taskName));
                    去站位指路绘制状态[taskName] = false;
                    sa.DebugMsg($"{taskName} 未全接到，移除去站位指路");
                    continue;
                }

                if (去站位指路绘制状态.GetValueOrDefault(taskName))
                    continue;
                foreach (var fw in taskFws)
                    sa.Method.RemoveDraw($"绘制黑洞接线 {taskName} G去接线 {fw.Name}.*");
                var guideFw = taskFws.First();
                sa.DebugMsg($"去站位吧 {taskName} | 玩家 {sa.GetPlayerJobByIndex(guideFw.PlayerIndex)}({guideFw.PlayerObjId:X8}) | GuidePos {guideFw.GuidePos}");
                // $"绘制黑洞接线 {taskName} G去站位";
                sa.DrawGuidance(guideFw.PlayerObjId, guideFw.GuidePos, 0, 7000, 去站位指路绘图名(taskName), sa.Data.DefaultSafeColor);
                去站位指路绘制状态[taskName] = true;
            }
        }
    }

    private void P3Guide_清理接线Framework(ScriptAccessory sa)
    {
        foreach (var fw in P3Guide__udmP3Param.接线FrameworkList)
        {
            if (fw.FwHandle != "")
                sa.Method.UnregistFrameworkUpdateAction(fw.FwHandle);
        }

        P3Guide__udmP3Param.接线FrameworkList.Clear();
        if (P3Guide__udmP3Param.当前接线任务Framework != "")
            sa.Method.UnregistFrameworkUpdateAction(P3Guide__udmP3Param.当前接线任务Framework);
        P3Guide__udmP3Param.当前接线任务Framework = "";
    }

    private Vector3 P3Guide_计算黑洞顺时针侧指路点(int realRegion)
    {
        var bhpos = P3Guide_BlackHoleBasePos.RotateAndExtend(P3Guide_Center, realRegion * -45f.DegToRad());
        return bhpos.RotateAndExtend(P3Guide_Center, -45f.DegToRad(), -4.979f);
    }

    private Vector3 P3Guide_计算两黑洞之间指路点(int realRegion1, int realRegion2)
    {
        var bhpos1 = P3Guide_BlackHoleBasePos.RotateAndExtend(P3Guide_Center, realRegion1 * -45f.DegToRad());
        var bhpos2 = P3Guide_BlackHoleBasePos.RotateAndExtend(P3Guide_Center, realRegion2 * -45f.DegToRad());
        var guideDir = bhpos1 + bhpos2 - P3Guide_Center * 2;
        if (guideDir.LengthSquared() < 0.001f)
            return P3Guide_计算黑洞顺时针侧指路点(realRegion1);
        guideDir = Vector3.Normalize(guideDir);
        return P3Guide_Center + guideDir * (P3Guide_BlackHoleBasePos.GetLength(P3Guide_Center) - 4.979f);
    }

    [ScriptMethod(name: "P3 · P3B2_冰封_转阶段", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47887"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B2_冰封_转阶段(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        P3Guide__udmP3Param.当前阶段 = 3210;
        sa.DebugMsg($"当前阶段为：P3B2 二运 冰封 {P3Guide__udmP3Param.当前阶段}");
        P3Guide__udmP3Param.凯夫卡方位 = P3Guide__udmP3Param.巨大凯夫卡方位获取(sa, false);
        P3Guide__udmP3Param.冰封北方位 = P3Guide_BlizKefkaIsNorth ? P3Guide__udmP3Param.凯夫卡方位 : (P3Guide__udmP3Param.凯夫卡方位 + 4) % 8;
        P3Guide__udmP3Param.西塔方位 = (P3Guide__udmP3Param.冰封北方位 + 2) % 8;
        P3Guide__udmP3Param.东塔方位 = (P3Guide__udmP3Param.冰封北方位 - 2 + 8) % 8;
        if (P3Guide_P3B1CaptainMode)
            sa.Method.MarkClear();
        P3Guide__udmP3Param.凯夫卡方位获取完毕.Set();
        sa.DebugMsg($"冰封北方位 继承自 凯夫卡方位 {P3Guide__udmP3Param.凯夫卡方位} C逆");
    }

    [ScriptMethod(name: "P3 · P3B2_冰封_引导路径", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47887"], userControl: true)]
    public void P3Guide_P3B2_冰封_引导路径一(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.冰封北方位 == -1)
        {
            if (!ScriptRuntime.Wait(sa, P3Guide__udmP3Param.凯夫卡方位获取完毕, 2000))
                return;
            P3Guide__udmP3Param.凯夫卡方位获取完毕.Reset();
        }

        if (P3Guide__udmP3Param.当前阶段 != 3210)
            return;
        P3Guide__udmP3Param.绘制冰封引导路径 = true;
        var myIndex = sa.GetMyIndex();
        // 盗火策略，第一步在上下；其余，第一步在场中
        var relativeUpDownPos = myIndex <= 3 ? new Vector3(100, 0, 110f) : new Vector3(100, 0, 90f);
        var initPos = P3Guide_BlizStg == P3Guide_BlizStgEnum.从上下引导后四角_盗火文档 ? relativeUpDownPos : P3Guide_Center;
        initPos = P3Guide__udmP3Param.基于凯夫卡旋转(initPos, P3Guide__udmP3Param.冰封北方位);
        // 在这里画一与二
        var targetPos = new Vector3(100, 0, 114.14f);
        // 根据位置旋转特定角度
        var rotDeg = myIndex switch
        {
            0 or 2 => P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH ? 0f : -45f,
            1 or 3 => P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH ? 0f : 45f,
            4 or 6 => P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH ? 180f : 135f,
            5 or 7 => P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH ? 180f : -135f
        };
        targetPos = targetPos.RotateAndExtend(P3Guide_Center, rotDeg.DegToRad(), P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH ? -3 : 0);
        targetPos = P3Guide__udmP3Param.基于凯夫卡旋转(targetPos, P3Guide__udmP3Param.冰封北方位);
        P3Guide__udmP3Param.第二枚黄圈引导位置 = targetPos;
        // 当前引路使用整合版青色，固定点间的下一步预览保留Usami危险色。
        sa.DrawGuidance(initPos, 0, 3000, $"冰封路径一 黄圈 1", UnifiedGuidanceColor);
        sa.DrawGuidance(initPos, targetPos, 0, 3000, $"冰封路径一 黄圈 1->2", sa.Data.DefaultDangerColor, preserveColor: true);
        sa.DrawGuidance(targetPos, 3000, 3000, $"冰封路径一 黄圈 2", UnifiedGuidanceColor);
    }

    [ScriptMethod(name: "P3 · P3B2_冰封_引导路径二", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:00A1"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B2_冰封_引导路径二(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3210)
            return;
        if (!P3Guide__udmP3Param.绘制冰封引导路径)
            return;
        P3Guide__udmP3Param.是第一次分摊 = !P3Guide__udmP3Param.是第一次分摊;
        var targetIdx = sa.GetPlayerIdIndex((uint)ev.TargetId);
        P3Guide__udmP3Param.分摊点TN = targetIdx <= 3;
        var myIndex = sa.GetMyIndex();
        if (P3Guide__udmP3Param.需要踩塔(myIndex))
            P3Guide_绘制冰封踩塔路径(sa);
        else
            P3Guide_绘制冰封分摊路径(sa);
    }

    private int P3Guide_获得踩塔方位(ScriptAccessory sa)
    {
        // NoCCHH 踩塔为场基（面向凯夫卡分左右），西塔 MT/H1/D1/D3，东塔 ST/H2/D2/D4
        // 其余踩塔为面基（面向场中分左右），西塔 ST/H2/D1/D3，东塔 MT/H1/D2/D4
        var myIndex = sa.GetMyIndex();
        if (P3Guide_BlizStg == P3Guide_BlizStgEnum.从场中引导后上下_NoCCHH)
            return myIndex is 0 or 2 or 4 or 6 ? P3Guide__udmP3Param.西塔方位 : P3Guide__udmP3Param.东塔方位;
        else
            return myIndex is 1 or 3 or 4 or 6 ? P3Guide__udmP3Param.西塔方位 : P3Guide__udmP3Param.东塔方位;
    }

    private void P3Guide_绘制冰封踩塔路径(ScriptAccessory sa)
    {
        Vector3 stackPos = P3Guide_Center;
        var towerRegion = P3Guide_获得踩塔方位(sa);
        Vector3 towerPos = new Vector3(100, 0, 110).RotateAndExtend(P3Guide_Center, towerRegion * 45f.DegToRad());
        // 凯夫卡一定先跺右脚出西塔，如果是踩塔，东塔玩家需要延迟指路，西塔玩家直接去
        bool towerDelay = towerRegion == (P3Guide_BlizKefkaIsNorth ? P3Guide__udmP3Param.东塔方位 : P3Guide__udmP3Param.西塔方位);
        if (P3Guide__udmP3Param.是第一次分摊)
        {
            sa.DrawGuidance(P3Guide__udmP3Param.第二枚黄圈引导位置, towerPos, 0, 3000, $"冰封路径二 黄圈 2->塔", sa.Data.DefaultDangerColor, preserveColor: true);
            sa.DrawCircle(towerPos, 3000, towerDelay ? 3500 : 2500, $"冰封路径二 塔范围", 5f, sa.Data.DefaultSafeColor);
            sa.DrawGuidance(towerPos, 3000, towerDelay ? 3500 : 2500, $"冰封路径二 黄圈 塔", UnifiedGuidanceColor);
            sa.DrawGuidance(towerPos, stackPos, 3000, towerDelay ? 3500 : 2500, $"冰封路径二 踩塔->分摊", sa.Data.DefaultDangerColor, preserveColor: true);
        }
        else
        {
            sa.DrawCircle(towerPos, towerDelay ? 1000 : 0, towerDelay ? 3000 : 4000, $"冰封路径二 塔范围", 6f, sa.Data.DefaultSafeColor);
            sa.DrawGuidance(towerPos, towerDelay ? 1000 : 0, towerDelay ? 3000 : 4000, $"冰封路径二 塔 第二轮", UnifiedGuidanceColor);
        }
    }

    private void P3Guide_绘制冰封分摊路径(ScriptAccessory sa)
    {
        Vector3 stackPos = P3Guide_Center;
        var towerRegion = P3Guide_获得踩塔方位(sa);
        Vector3 towerPos = new Vector3(100, 0, 110).RotateAndExtend(P3Guide_Center, towerRegion * 45f.DegToRad());
        bool towerDelay = towerRegion == (P3Guide_BlizKefkaIsNorth ? P3Guide__udmP3Param.东塔方位 : P3Guide__udmP3Param.西塔方位);
        if (P3Guide__udmP3Param.是第一次分摊)
        {
            sa.DrawGuidance(P3Guide__udmP3Param.第二枚黄圈引导位置, stackPos, 0, 3000, $"冰封路径二 黄圈 2->分摊", sa.Data.DefaultDangerColor, preserveColor: true);
            sa.DrawGuidance(stackPos, 3000, towerDelay ? 3500 : 2500, $"冰封路径二 黄圈 分摊", UnifiedGuidanceColor);
            sa.DrawGuidance(stackPos, towerPos, 3000, towerDelay ? 3500 : 2500, $"冰封路径二 分摊->踩塔", sa.Data.DefaultDangerColor, preserveColor: true);
        }
        else
        {
            sa.DrawGuidance(stackPos, towerDelay ? 1000 : 0, towerDelay ? 3000 : 4000, $"冰封路径二 分摊 第二轮", UnifiedGuidanceColor);
        }
    }

    [ScriptMethod(name: "P3 · P3B2_轰击/顶起", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47875", "TargetIndex:1"], userControl: true)]
    public void P3Guide_P3B2_轰击旋风(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        if (P3Guide__udmP3Param.当前阶段 != 3210)
            return;
        if (Vector3.Distance(P3Guide__udmP3Param.第一次轰击位置, ev.TargetPosition) > 80)
            P3Guide__udmP3Param.第一次轰击位置 = ev.TargetPosition;
        else
        {
            // 顺便恢复透明度
            var obj1 = sa.GetById(P3Guide__udmP3Param.ObjectId_卡奥斯);
            sa.AlphaModify(obj1, 1f, currentAlpha => currentAlpha <= 0.8f);
            var obj2 = sa.GetById(P3Guide__udmP3Param.ObjectId_艾克斯迪司);
            sa.AlphaModify(obj2, 1f, currentAlpha => currentAlpha <= 0.8f);
        }
    }

    [ScriptMethod(name: "P3 · P3B2_顶起删除轰击旋风", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47878", "TargetIndex:1"], userControl: P3Guide_Debugging)]
    public void P3Guide_P3B2_顶起删除轰击旋风(Event ev, ScriptAccessory sa)
    {
        using var eventScope = ScriptRuntime.Enter(sa);
        sa.Method.RemoveDraw($"轰击旋风.*");
        P3Guide__udmP3Param.当前阶段 = 3300;
    }

    [ScriptMethod(name: "P3 · P3B2_冰封移动提示", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47889"], userControl: true)]
    public void P3Guide_P3B2_冰封移动提示(Event ev, ScriptAccessory sa)
    {
        _ = ScriptRuntime.RunInline(sa, async () =>
        {
            if (P3Guide__udmP3Param.当前阶段 != 3210)
                return;
            var runId = P3Guide__runId;
            await ScriptRuntime.Delay(sa, 1000);
            if (runId != P3Guide__runId)
                return;
            if (P3Guide__udmP3Param.当前阶段 != 3210)
                return;
            sa.TextInfo($"远离场中 动动动", 3000);
            sa.TTS($"远离场中 动动动", 3);
        });
    }
#endregion P3 指路与特殊绘制
    [ScriptMethod(name: "P4 (阶段控制)", eventType: EventTypeEnum.PlayActionTimeline, eventCondition: ["Id:7747"], userControl: false)]
    public void P4_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 3 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["SourceDataId"], "18475"))
        {
            return;
        }

        if (!preserveDrawingsWhileSwitchingPhase)
        {
            accessory.Method.RemoveDraw(".*");
        }

        StopPreviousPhase(accessory, 4);
        majorPhase = 4;
        phase = 1;
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P4 新生艾克斯迪司 (数据收集)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:2056"], userControl: false)]
    public void P4_新生艾克斯迪司_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        var targetObject = accessory.Data.Objects.SearchById(targetId);
        if (targetObject == null || !targetObject.IsValid())
        {
            return;
        }
        else
        {
            if (targetObject.DataId != 19510)
            {
                return;
            }
        }

        if (string.Equals(@event["Param"], "1122"))
        {
            phase4_fakeNeoExdeathAction = false;
        }

        if (string.Equals(@event["Param"], "1121"))
        {
            phase4_fakeNeoExdeathAction = true;
        }
    }

    [ScriptMethod(name: "P4 卡奥斯 (数据收集)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:2056"], userControl: false)]
    public void P4_卡奥斯_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        var targetObject = accessory.Data.Objects.SearchById(targetId);
        if (targetObject == null || !targetObject.IsValid())
        {
            return;
        }
        else
        {
            if (targetObject.DataId != 19507)
            {
                return;
            }
        }

        if (string.Equals(@event["Param"], "1120"))
        {
            phase4_fakeChaosAction = false;
        }

        if (string.Equals(@event["Param"], "1119"))
        {
            phase4_fakeChaosAction = true;
        }
    }

    [ScriptMethod(name: "P4 诅咒之嚎 (指示清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5543"], userControl: false)]
    public void P4_诅咒之嚎_指示清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P4_诅咒之嚎_类型指示1_{targetId}");
        accessory.Method.RemoveDraw($"P4_诅咒之嚎_类型指示2_{targetId}");
    }

    [ScriptMethod(name: "P4 叉形闪电 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5544"])]
    public void P4_叉形闪电_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 4250;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P4_叉形闪电_范围_{targetId}", scale: new(8), owner: targetId, delay: delay, duration: duration);
        if (!phase4_fakeNeoExdeathAction)
        {
            currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
        }
        else
        {
            currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
        }

        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P4 叉形闪电 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5544"], userControl: false)]
    public void P4_叉形闪电_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P4_叉形闪电_范围_{targetId}");
    }

    [ScriptMethod(name: "P4 水属性压缩 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5545"])]
    public void P4_水属性压缩_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 4250;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P4_水属性压缩_范围_{targetId}", scale: new(8), owner: targetId, delay: delay, duration: duration);
        if (!phase4_fakeNeoExdeathAction)
        {
            currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
        }
        else
        {
            currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
        }

        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P4 水属性压缩 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5545"], userControl: false)]
    public void P4_水属性压缩_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P4_水属性压缩_范围_{targetId}");
    }

    [ScriptMethod(name: "P4 混沌之炎 (引导范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5547"])]
    public void P4_混沌之炎_引导范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        if (phase4_disableStrayBaitOnOthers)
        {
            if (targetId != accessory.Data.Me)
            {
                return;
            }
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 5500;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (!phase4_fakeChaosAction)
        {
            currentProperties = DrawTools.Create(accessory, name: $"P4_混沌之炎_引导范围_{targetId}", scale: new(6), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
        else
        {
            currentProperties = DrawTools.Create(accessory, name: $"P4_混沌之炎_引导范围_{targetId}", scale: new(40), innerScale: new(6), radian: float.Pi * 2, owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Donut, currentProperties);
        }
    }

    [ScriptMethod(name: "P4 混沌之炎 (引导范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5547"], userControl: false)]
    public void P4_混沌之炎_引导范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P4_混沌之炎_引导范围_{targetId}");
    }

    [ScriptMethod(name: "P4 混沌之水 (引导范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5548"])]
    public void P4_混沌之水_引导范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        if (phase4_disableStrayBaitOnOthers)
        {
            if (targetId != accessory.Data.Me)
            {
                return;
            }
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 5500;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (!phase4_fakeChaosAction)
        {
            currentProperties = DrawTools.Create(accessory, name: $"P4_混沌之水_引导范围_{targetId}", scale: new(40), innerScale: new(6), radian: float.Pi * 2, owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Donut, currentProperties);
        }
        else
        {
            currentProperties = DrawTools.Create(accessory, name: $"P4_混沌之水_引导范围_{targetId}", scale: new(6), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
    }

    [ScriptMethod(name: "P4 混沌之水 (引导范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5548"], userControl: false)]
    public void P4_混沌之水_引导范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P4_混沌之水_引导范围_{targetId}");
    }

    [ScriptMethod(name: "P4 混沌之炎 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47906|47907)$"])]
    public void P4_混沌之炎_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        Vector3 effectPosition = ARENA_CENTER;
        try
        {
            effectPosition = JsonConvert.DeserializeObject<Vector3>(@event["EffectPosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("EffectPosition deserialization failed.");
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (string.Equals(@event["ActionId"], "47906"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6), position: effectPosition, color: accessory.Data.DefaultDangerColor, duration: 5000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }

        if (string.Equals(@event["ActionId"], "47907"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(40), innerScale: new(6), radian: float.Pi * 2, position: effectPosition, color: accessory.Data.DefaultDangerColor, duration: 5000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Donut, currentProperties);
        }
    }

    [ScriptMethod(name: "P4 混沌之水 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47908|47909)$"])]
    public void P4_混沌之水_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        Vector3 effectPosition = ARENA_CENTER;
        try
        {
            effectPosition = JsonConvert.DeserializeObject<Vector3>(@event["EffectPosition"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("EffectPosition deserialization failed.");
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        if (string.Equals(@event["ActionId"], "47908"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(40), innerScale: new(6), radian: float.Pi * 2, position: effectPosition, color: accessory.Data.DefaultDangerColor, duration: 5000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Donut, currentProperties);
        }

        if (string.Equals(@event["ActionId"], "47909"))
        {
            currentProperties = DrawTools.Create(accessory, scale: new(6), position: effectPosition, color: accessory.Data.DefaultDangerColor, duration: 5000);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
    }

    [ScriptMethod(name: "P4 超越死亡与亚拉戈领域 (数据收集)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(1382|454|5464)$"], userControl: false)]
    public void P4_超越死亡与亚拉戈领域_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (phase4_statusWithDurationCounter >= 8)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int targetIndex = accessory.Data.PartyList.IndexOf(((uint)targetId));
        if (!isLegalPartyIndex(targetIndex))
        {
            return;
        }

        lock (phase4_isBeyondDeath)
        {
            if (string.Equals(@event["StatusID"], "1382"))
            {
                phase4_isBeyondDeath[targetIndex] = true;
            }

            if (string.Equals(@event["StatusID"], "5464"))
            { // Square Enix sucks.
                phase4_isBeyondDeath[targetIndex] = true;
            }

            if (string.Equals(@event["StatusID"], "454"))
            {
                phase4_isBeyondDeath[targetIndex] = false;
            }

            Interlocked.Increment(ref phase4_statusWithDurationCounter);
            if (phase4_statusWithDurationCounter == 8)
            {
                if (enableDebugLogging)
                {
                    accessory.Log.Debug($"""
                                             phase4_isBeyondDeath:{string.Join(",", phase4_isBeyondDeath)}
                                             """);
                }
            }
        }
    }

    [ScriptMethod(name: "P4 生者之伤与死者之伤 (数据收集)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(5541|5542|4887|4888)$"], userControl: false)]
    public void P4_生者之伤与死者之伤_数据收集(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (phase4_statusWithoutDurationCounter >= 8)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int targetIndex = accessory.Data.PartyList.IndexOf(((uint)targetId));
        if (!isLegalPartyIndex(targetIndex))
        {
            return;
        }

        lock (phase4_isWhiteWound)
        {
            if (string.Equals(@event["StatusID"], "5541"))
            {
                phase4_isWhiteWound[targetIndex] = true;
            }

            if (string.Equals(@event["StatusID"], "4887"))
            { // Square Enix sucks again.
                phase4_isWhiteWound[targetIndex] = true;
            }

            if (string.Equals(@event["StatusID"], "5542"))
            {
                phase4_isWhiteWound[targetIndex] = false;
            }

            if (string.Equals(@event["StatusID"], "4888"))
            { // Square Enix sucks again.
                phase4_isWhiteWound[targetIndex] = false;
            }

            Interlocked.Increment(ref phase4_statusWithoutDurationCounter);
            if (phase4_statusWithoutDurationCounter == 8)
            {
                if (enableDebugLogging)
                {
                    accessory.Log.Debug($"""
                                             phase4_isWhiteWound:{string.Join(",", phase4_isWhiteWound)}
                                             """);
                }
            }
        }
    }

    [ScriptMethod(name: "P4 生死之境 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:50070"])]
    public void P4_生死之境_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(2, 48), owner: sourceId, color: colourOfExtremelyDangerousAttacks.V4.WithW(2), duration: 5500);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Rect, currentProperties);
    }

    [ScriptMethod(name: "P4 生者黑暗光与死者黑暗光 (安全区范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(50068|50069)$"])]
    public void P4_生者黑暗光与死者黑暗光_安全区范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        int myIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
        if (!isLegalPartyIndex(myIndex))
        {
            return;
        }

        if (phase4_isBeyondDeath[myIndex])
        {
            if (phase4_isWhiteWound[myIndex])
            {
                if (string.Equals(@event["ActionId"], "50069"))
                {
                    return;
                }
            }
            else
            {
                if (string.Equals(@event["ActionId"], "50068"))
                {
                    return;
                }
            }
        }
        else
        {
            if (phase4_isWhiteWound[myIndex])
            {
                if (string.Equals(@event["ActionId"], "50068"))
                {
                    return;
                }
            }
            else
            {
                if (string.Equals(@event["ActionId"], "50069"))
                {
                    return;
                }
            }
        }

        var currentProperties = DrawTools.Create(accessory, scale: new(21, 47), owner: sourceId, color: accessory.Data.DefaultSafeColor, duration: 5500);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Rect, currentProperties);
    }

#region P4 指路
    private const string P4Guide_DrawPrefix = "KDYD_P4";
    private const string P4Guide_DebugLogPath = @"e:\game\Workplace\Kodd\KDYD_P4_debug.log";
    private static readonly Vector3 P4Guide_P4ArenaCenter = new Vector3(100.0f, 0.0f, 100.0f);
    private static readonly Vector3 P4Guide_DefaultNorth = new Vector3(0.0f, 0.0f, -1.0f);
    private static readonly Vector4 P4Guide_SolidDangerRed = new Vector4(1.0f, 0.0f, 0.0f, 1.0f);
    private static readonly string[] P4Guide_PartyPriorityLabels = new[]
    {
        "MT",
        "ST",
        "H1",
        "H2",
        "D1",
        "D2",
        "D3",
        "D4"
    };
    private static readonly uint[] P4Guide_P4TrackedStatusIds = new uint[]
    {
        5541,
        5542,
        5543,
        5544,
        5545,
        5546,
        5547,
        5548,
        454,
        1382
    };
    private static readonly MarkType[] P4Guide_P4LeftMarks = new[]
    {
        MarkType.Attack1,
        MarkType.Attack2,
        MarkType.Attack3,
        MarkType.Attack4,
        MarkType.Attack5,
        MarkType.Attack6,
        MarkType.Attack7,
        MarkType.Attack8
    };
    private static readonly MarkType[] P4Guide_P4RightMarks = new[]
    {
        MarkType.Bind1,
        MarkType.Bind2,
        MarkType.Bind3,
        MarkType.Circle,
        MarkType.Stop1,
        MarkType.Stop2,
        MarkType.Cross,
        MarkType.Square
    };
    private static readonly MarkType[] P4Guide_P4PetrifyTrueMarks = new[]
    {
        MarkType.Stop1,
        MarkType.Stop2
    };
    private static readonly MarkType[] P4Guide_P4PetrifyFalseMarks = new[]
    {
        MarkType.Bind1,
        MarkType.Bind2
    };
    private static readonly float[] P4Guide_P4CardinalClocks = new[]
    {
        0.0f,
        3.0f,
        6.0f,
        9.0f
    };
    private static readonly float[] P4Guide_P4FinalHalfClocks = new[]
    {
        11.5f,
        12.5f,
        2.5f,
        3.5f,
        5.5f,
        6.5f,
        8.5f,
        9.5f
    };
    private ScriptAccessory P4Guide__acc;
    private P4Guide_Phase P4Guide__phase = P4Guide_Phase.Init;
    private int P4Guide__generation;
    private readonly object P4Guide__p4Lock = new object ();
    private readonly object P4Guide__p4CommandMarkTimerLock = new object ();
    private readonly int[, ] P4Guide__p4StatusStateByPartyAndStatus = new int[8, 10];
    private readonly long[, ] P4Guide__p4StatusExpiresAtByPartyAndStatus = new long[8, 10];
    private readonly P4Guide_P4HalfSide[] P4Guide__p4ResolvedSideByPartyIndex = new P4Guide_P4HalfSide[8];
    private readonly P4Guide_P4HalfColor[] P4Guide__p4ResolvedColorByPartyIndex = new P4Guide_P4HalfColor[8];
    private readonly MarkType? [] P4Guide__p4CommandMarkByPartyIndex = new MarkType? [8];
    private readonly List<P4Guide_P4BuffRecord> P4Guide__p4BuffRecords = new List<P4Guide_P4BuffRecord>();
    private readonly List<P4Guide_P4BuffGroup> P4Guide__p4BuffGroups = new List<P4Guide_P4BuffGroup>();
    private readonly List<P4Guide_P4DangerRecord> P4Guide__p4DangerRecords = new List<P4Guide_P4DangerRecord>();
    private readonly object P4Guide__p4DebugFileLock = new object ();
    private Timer P4Guide__p4CommandMarkClearTimer;
    private int P4Guide__p4LaterMarkApplyToken;
    private P4Guide_P4ChainStep P4Guide__p4ChainStep = P4Guide_P4ChainStep.None;
    private int P4Guide__p4ChainRound;
    private int P4Guide__p4ChainStepGeneration;
    private bool P4Guide__p4BuffGroupsScheduled;
    private bool P4Guide__p4BuffGroupsScheduleQueued;
    private bool P4Guide__p4FGroupDangerDrawn;
    private long P4Guide__p4FGroupStartedAt;
    private P4Guide_P4ElementCall P4Guide__p4CElementCall = P4Guide_P4ElementCall.Unknown;
    private P4Guide_P4ElementCall P4Guide__p4FElementCall = P4Guide_P4ElementCall.Unknown;
    private int P4Guide__p4XParam;
    private long P4Guide__p4XExpiresAt;
    private long P4Guide__p4XUpdatedAt;
    private int P4Guide__p4CParam;
    private long P4Guide__p4CExpiresAt;
    private long P4Guide__p4CUpdatedAt;
    private int P4Guide__p4XEventCount;
    private int P4Guide__p4GroupSnapshotParam;
    private long P4Guide__p4GroupSnapshotAt;
    private int P4Guide__p4FourthXParam;
    private long P4Guide__p4FourthSnapshotAt;
    private Vector3 P4Guide__p4FourthTargetPosition;
    private Vector3 P4Guide__p4FourthNewTwelveDirection;
    private bool P4Guide__p4FourthDirectionReady;
    private Vector3 P4Guide__p4HotpotBlueSourcePosition;
    private Vector3 P4Guide__p4HotpotPurpleSourcePosition;
    private bool P4Guide__p4HotpotBlueSourceReady;
    private bool P4Guide__p4HotpotPurpleSourceReady;
    private bool P4Guide__p4HotpotResolved;
    // XML 的两轮石化列表：0=无，1=背对（真眼），2=面对（假眼）。加状态时保存真假，不用后来的真伪窗口覆盖。
    private readonly int[,] P4Guide__p4XmlPetrifyStates = new int[2, 8];
    private readonly bool[] P4Guide__p4XmlPetrifyDrawn = new bool[2];
    private readonly Dictionary<uint, Vector3>[] P4Guide__p4XmlPetrifyTargets = { new(), new() };
    private bool P4Guide__p4XmlPetrifyTrueEye;
    private int P4Guide__p4XmlPetrifyPhase;
    private void P4Guide_Init(ScriptAccessory accessory)
    {
        P4Guide__acc = accessory;
        P4Guide__phase = P4Guide_Phase.Init;
        P4Guide__generation++;
        P4Guide_ResetP4State();
        P4Guide_CommandMarkClear(accessory);
    }

    private void P4Guide_ResetMechanic(ScriptAccessory accessory, bool removeDraw = true)
    {
        P4Guide__generation++;
        P4Guide_ResetP4State();

        if (removeDraw)
            accessory.Method.RemoveDraw($"{P4Guide_DrawPrefix}_.*");
        P4Guide_CommandMarkClear(accessory);
    }

    private void P4Guide_ResetP4State()
    {
        P4Guide_CancelP4CommandMarkClearTimer();
        P4Guide_CancelP4LaterCommandMarkApply();
        lock (P4Guide__p4Lock)
        {
            Array.Clear(P4Guide__p4StatusStateByPartyAndStatus, 0, P4Guide__p4StatusStateByPartyAndStatus.Length);
            Array.Clear(P4Guide__p4StatusExpiresAtByPartyAndStatus, 0, P4Guide__p4StatusExpiresAtByPartyAndStatus.Length);
            Array.Clear(P4Guide__p4ResolvedSideByPartyIndex, 0, P4Guide__p4ResolvedSideByPartyIndex.Length);
            Array.Clear(P4Guide__p4ResolvedColorByPartyIndex, 0, P4Guide__p4ResolvedColorByPartyIndex.Length);
            Array.Clear(P4Guide__p4CommandMarkByPartyIndex, 0, P4Guide__p4CommandMarkByPartyIndex.Length);
            P4Guide__p4BuffRecords.Clear();
            P4Guide__p4BuffGroups.Clear();
            P4Guide__p4DangerRecords.Clear();
            P4Guide__p4ChainStep = P4Guide_P4ChainStep.None;
            P4Guide__p4ChainRound = 0;
            P4Guide__p4ChainStepGeneration++;
            P4Guide__p4BuffGroupsScheduled = false;
            P4Guide__p4BuffGroupsScheduleQueued = false;
            P4Guide__p4FGroupDangerDrawn = false;
            P4Guide__p4FGroupStartedAt = 0;
            P4Guide__p4CElementCall = P4Guide_P4ElementCall.Unknown;
            P4Guide__p4FElementCall = P4Guide_P4ElementCall.Unknown;
            P4Guide__p4XParam = 0;
            P4Guide__p4XExpiresAt = 0;
            P4Guide__p4XUpdatedAt = 0;
            P4Guide__p4CParam = 0;
            P4Guide__p4CExpiresAt = 0;
            P4Guide__p4CUpdatedAt = 0;
            P4Guide__p4XEventCount = 0;
            P4Guide__p4GroupSnapshotParam = 0;
            P4Guide__p4GroupSnapshotAt = 0;
            P4Guide__p4FourthXParam = 0;
            P4Guide__p4FourthSnapshotAt = 0;
            P4Guide__p4FourthTargetPosition = default;
            P4Guide__p4FourthNewTwelveDirection = P4Guide_DefaultNorth;
            P4Guide__p4FourthDirectionReady = false;
            P4Guide__p4HotpotBlueSourcePosition = default;
            P4Guide__p4HotpotPurpleSourcePosition = default;
            P4Guide__p4HotpotBlueSourceReady = false;
            P4Guide__p4HotpotPurpleSourceReady = false;
            P4Guide__p4HotpotResolved = false;
            Array.Clear(P4Guide__p4XmlPetrifyStates, 0, P4Guide__p4XmlPetrifyStates.Length);
            Array.Clear(P4Guide__p4XmlPetrifyDrawn, 0, P4Guide__p4XmlPetrifyDrawn.Length);
            P4Guide__p4XmlPetrifyTargets[0].Clear();
            P4Guide__p4XmlPetrifyTargets[1].Clear();
            P4Guide__p4XmlPetrifyTrueEye = false;
            P4Guide__p4XmlPetrifyPhase = 41;
        }
    }

    private void P4Guide_QTTS(string text, int rate = 0)
    {
        if (P4Guide__acc == null)
            return;
        P4Guide__acc.TTS(text, rate);
    }

    private void P4Guide_QText(string text, int duration, bool isWarning = false)
    {
        if (P4Guide__acc == null)
            return;
        P4Guide__acc.TextInfo(text, duration, isWarning);
    }

    private void P4Guide_Alert(string text, int duration = 3000, bool isWarning = true)
    {
        P4Guide_QTTS(text);
        P4Guide_QText(text, duration, isWarning);
    }

    private void P4Guide_DebugEcho(ScriptAccessory accessory, string message)
    {
        if (!P4Guide_DeveloperMode)
            return;
        accessory.Log.Debug($"[KDYD_P4] {message}");
        accessory.Method.SendChat($"/e [KDYD_P4] {message}");
        try
        {
            lock (P4Guide__p4DebugFileLock)
            {
                File.AppendAllText(P4Guide_DebugLogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [KDYD_P4] {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }

    private bool P4Guide_AnyP4MarksEnabled => P4Guide_EnableP4HotpotMarks || P4Guide_EnableP4LaterMarks;

    private void P4Guide_CommandMarkClear(ScriptAccessory accessory)
    {
        if (!P4Guide_AnyP4MarksEnabled)
            return;
        accessory.Method.MarkClear();
    }

    private void P4Guide_CommandMarkPartyMember(ScriptAccessory accessory, int partyIndex, MarkType markType)
    {
        if (!P4Guide_AnyP4MarksEnabled)
            return;
        if (partyIndex < 0 || partyIndex >= accessory.Data.PartyList.Count)
            return;
        accessory.Method.Mark(accessory.Data.PartyList[partyIndex], markType);
    }

    private void P4Guide_ClearP4CommandMarksNow(ScriptAccessory accessory)
    {
        P4Guide_CancelP4CommandMarkClearTimer();
        P4Guide_CancelP4LaterCommandMarkApply();
        P4Guide_CommandMarkClear(accessory);
    }

    private void P4Guide_CancelP4LaterCommandMarkApply()
    {
        Interlocked.Increment(ref P4Guide__p4LaterMarkApplyToken);
    }

    private void P4Guide_CancelP4CommandMarkClearTimer()
    {
        lock (P4Guide__p4CommandMarkTimerLock)
        {
            P4Guide__p4CommandMarkClearTimer?.Dispose();
            P4Guide__p4CommandMarkClearTimer = null;
        }
    }

    private void P4Guide_ReplaceP4CommandMarkClearTimer(Timer timer)
    {
        lock (P4Guide__p4CommandMarkTimerLock)
        {
            P4Guide__p4CommandMarkClearTimer?.Dispose();
            P4Guide__p4CommandMarkClearTimer = timer;
        }
    }

    private void P4Guide_ScheduleP4CommandMarkClear(ScriptAccessory accessory, int generation, int durationMs)
    {
        Timer timer = null;
        timer = new Timer(_ =>
        {
            try
            {
                if (P4Guide__generation != generation)
                    return;
                accessory.Method.MarkClear();
            }
            finally
            {
                lock (P4Guide__p4CommandMarkTimerLock)
                {
                    if (ReferenceEquals(P4Guide__p4CommandMarkClearTimer, timer))
                        P4Guide__p4CommandMarkClearTimer = null;
                }

                timer?.Dispose();
            }
        }, null, Math.Max(0, durationMs), Timeout.Infinite);
        P4Guide_ReplaceP4CommandMarkClearTimer(timer);
    }

    private static long P4Guide_NowMs()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    private static bool P4Guide_TryGetDurationMs(Event @event, out int durationMs)
    {
        durationMs = 0;
        var raw = @event["DurationMilliseconds"];
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration))
            return false;
        if (duration <= 0.0 || duration > int.MaxValue)
            return false;
        durationMs = (int)Math.Round(duration);
        return durationMs > 0;
    }

    private static bool P4Guide_TryParseUInt(string text, out uint value)
    {
        value = 0;
        return !string.IsNullOrWhiteSpace(text) && uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool P4Guide_TryGetActionId(Event @event, out uint actionId)
    {
        return P4Guide_TryParseUInt(@event["ActionId"], out actionId);
    }

    private static bool P4Guide_TryGetStatusId(Event @event, out uint statusId)
    {
        var raw = @event["StatusID"];
        if (string.IsNullOrWhiteSpace(raw))
            raw = @event["StatusId"];
        return P4Guide_TryParseUInt(raw, out statusId);
    }

    private static bool P4Guide_TryGetTargetId(Event @event, out uint targetId)
    {
        var raw = @event["TargetId"];
        if (string.IsNullOrWhiteSpace(raw))
            raw = @event["TargetID"];
        if (!EventExtensions.TryParseObjectId(raw, out targetId))
            targetId = (uint)@event.TargetId;
        return targetId != 0 && targetId != P4Guide_InvalidObjectId;
    }

    private static bool P4Guide_TryGetTargetDataId(Event @event, ScriptAccessory accessory, out uint dataId)
    {
        dataId = 0;
        var raw = @event["TargetDataId"];
        if (string.IsNullOrWhiteSpace(raw))
            raw = @event["TargetDataID"];
        if (string.IsNullOrWhiteSpace(raw))
            raw = @event["DataId"];
        if (string.IsNullOrWhiteSpace(raw))
            raw = @event["DataID"];
        if (P4Guide_TryParseUInt(raw, out dataId) && dataId != 0)
            return true;
        if (!P4Guide_TryGetTargetId(@event, out var targetId))
            return false;
        var obj = accessory.Data.Objects.SearchById(targetId);
        if (obj == null)
            return false;
        dataId = obj.DataId;
        return dataId != 0;
    }

    private static Vector3 P4Guide_ResolveEventTargetPosition(Event @event, ScriptAccessory accessory)
    {
        var position = @event.TargetPosition;
        if (P4Guide_IsLikelyArenaPosition(position))
            return position;
        if (P4Guide_TryGetTargetId(@event, out var targetId))
        {
            var obj = accessory.Data.Objects.SearchById(targetId);
            if (obj != null)
                return obj.Position;
        }

        return position;
    }

    private static uint P4Guide_GetMyId(ScriptAccessory accessory)
    {
        var myObject = accessory.Data.MyObject;
        if (myObject != null)
        {
            var myObjectId = (uint)myObject.EntityId;
            if (myObjectId != 0 && myObjectId != P4Guide_InvalidObjectId)
                return myObjectId;
        }

        return accessory.Data.Me;
    }

    private static int P4Guide_GetMyIndex(ScriptAccessory accessory)
    {
        return accessory.GetPlayerIdIndex(P4Guide_GetMyId(accessory));
    }

    private static string P4Guide_FormatObjectId(uint objectId)
    {
        return objectId == 0 ? "-" : objectId.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static string P4Guide_FormatPosition(Vector3 position)
    {
        return $"({position.X:F2},{position.Y:F2},{position.Z:F2})";
    }

    private static string P4Guide_PartyPriorityLabel(int partyIndex)
    {
        if (partyIndex < 0)
            return "-";
        return partyIndex < P4Guide_PartyPriorityLabels.Length ? P4Guide_PartyPriorityLabels[partyIndex] : $"P{partyIndex + 1}";
    }

    private static bool P4Guide_IsLikelyArenaPosition(Vector3 position)
    {
        return position.X > 50.0f && position.X < 150.0f && position.Z > 50.0f && position.Z < 150.0f;
    }

    private static bool P4Guide_TryNormalizeFromCenter(Vector3 position, out Vector3 direction)
    {
        var delta = new Vector3(position.X - P4Guide_P4ArenaCenter.X, 0.0f, position.Z - P4Guide_P4ArenaCenter.Z);
        var length = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
        if (length < 0.001f)
        {
            direction = P4Guide_DefaultNorth;
            return false;
        }

        direction = new Vector3(delta.X / length, 0.0f, delta.Z / length);
        return true;
    }

    private static Vector3 P4Guide_RightVectorFromNewTwelve(Vector3 newTwelveDirection)
    {
        return new Vector3(-newTwelveDirection.Z, 0.0f, newTwelveDirection.X);
    }

    private static P4Guide_P4HalfSide P4Guide_SideOfPosition(Vector3 position, Vector3 rightVector)
    {
        var delta = new Vector3(position.X - P4Guide_P4ArenaCenter.X, 0.0f, position.Z - P4Guide_P4ArenaCenter.Z);
        var dot = delta.X * rightVector.X + delta.Z * rightVector.Z;
        return dot >= 0.0f ? P4Guide_P4HalfSide.Right : P4Guide_P4HalfSide.Left;
    }

    private static P4Guide_P4HalfColor P4Guide_OppositeColor(P4Guide_P4HalfColor color)
    {
        if (color == P4Guide_P4HalfColor.Blue)
            return P4Guide_P4HalfColor.Purple;
        if (color == P4Guide_P4HalfColor.Purple)
            return P4Guide_P4HalfColor.Blue;
        return P4Guide_P4HalfColor.Unknown;
    }

    private static bool P4Guide_TryGetP4TrackedStatusIndex(uint statusId, out int index)
    {
        if (statusId >= 5541 && statusId <= 5548)
        {
            index = (int)(statusId - 5541);
            return true;
        }

        if (statusId == 454)
        {
            index = 8;
            return true;
        }

        if (statusId == 1382)
        {
            index = 9;
            return true;
        }

        index = -1;
        return false;
    }

    private static bool P4Guide_TryGetP4StateValueFromParam(int param, out int value)
    {
        if (param == 1122 || param == 1120)
        {
            value = P4Guide_P4StateTrue;
            return true;
        }

        if (param == 1121 || param == 1119)
        {
            value = P4Guide_P4StateFalse;
            return true;
        }

        value = P4Guide_P4StateUnknown;
        return false;
    }

    private static bool P4Guide_TryGetP4DirectTrueStatus(uint statusId, out uint trueStatusId)
    {
        switch (statusId)
        {
            case 4887:
                trueStatusId = 5542;
                return true;
            case 4888:
                trueStatusId = 5541;
                return true;
            case 5464:
                trueStatusId = 454;
                return true;
            default:
                trueStatusId = 0;
                return false;
        }
    }

    private bool P4Guide_TryGetActiveP4StateValueLocked(long now, out int value, out string windowName, out int param, out int remainingMs)
    {
        value = P4Guide_P4StateUnknown;
        windowName = "-";
        param = 0;
        remainingMs = 0;
        var hasX = P4Guide__p4XParam != 0 && now <= P4Guide__p4XExpiresAt;
        var hasC = P4Guide__p4CParam != 0 && now <= P4Guide__p4CExpiresAt;
        if (!hasX && !hasC)
            return false;
        if (hasX && (!hasC || P4Guide__p4XUpdatedAt >= P4Guide__p4CUpdatedAt))
        {
            windowName = "X";
            param = P4Guide__p4XParam;
            remainingMs = P4Guide_RemainingMs(P4Guide__p4XExpiresAt, now);
        }
        else
        {
            windowName = "C";
            param = P4Guide__p4CParam;
            remainingMs = P4Guide_RemainingMs(P4Guide__p4CExpiresAt, now);
        }

        return P4Guide_TryGetP4StateValueFromParam(param, out value);
    }

    private static bool P4Guide_TryResolveExclusiveP4Truth(int stateA, uint statusA, int stateB, uint statusB, out uint trueStatus)
    {
        if (stateA == P4Guide_P4StateTrue)
        {
            trueStatus = statusA;
            return true;
        }

        if (stateB == P4Guide_P4StateTrue)
        {
            trueStatus = statusB;
            return true;
        }

        if (stateA == P4Guide_P4StateFalse)
        {
            trueStatus = statusB;
            return true;
        }

        if (stateB == P4Guide_P4StateFalse)
        {
            trueStatus = statusA;
            return true;
        }

        trueStatus = 0;
        return false;
    }

    private static bool P4Guide_TryResolveP4PlayerColor(int[, ] states, int partyIndex, out P4Guide_P4HalfColor color, out uint trueShapeStatus, out uint trueColorStatus)
    {
        color = P4Guide_P4HalfColor.Unknown;
        trueShapeStatus = 0;
        trueColorStatus = 0;
        if (partyIndex < 0 || partyIndex >= 8)
            return false;
        if (!P4Guide_TryResolveExclusiveP4Truth(states[partyIndex, 0], 5541, states[partyIndex, 1], 5542, out trueShapeStatus))
            return false;
        if (!P4Guide_TryResolveExclusiveP4Truth(states[partyIndex, 8], 454, states[partyIndex, 9], 1382, out trueColorStatus))
            return false;
        if ((trueShapeStatus == 5541 && trueColorStatus == 454) || (trueShapeStatus == 5542 && trueColorStatus == 1382))
        {
            color = P4Guide_P4HalfColor.Blue;
            return true;
        }

        if ((trueShapeStatus == 5541 && trueColorStatus == 1382) || (trueShapeStatus == 5542 && trueColorStatus == 454))
        {
            color = P4Guide_P4HalfColor.Purple;
            return true;
        }

        return false;
    }

    private static P4Guide_P4HalfSide P4Guide_SideForColor(P4Guide_P4HalfColor color, P4Guide_P4HalfColor leftColor, P4Guide_P4HalfColor rightColor)
    {
        if (color == leftColor)
            return P4Guide_P4HalfSide.Left;
        if (color == rightColor)
            return P4Guide_P4HalfSide.Right;
        return P4Guide_P4HalfSide.Unknown;
    }

    private static string P4Guide_FormatP4Side(P4Guide_P4HalfSide side)
    {
        switch (side)
        {
            case P4Guide_P4HalfSide.Left:
                return "L";
            case P4Guide_P4HalfSide.Right:
                return "R";
            default:
                return "-";
        }
    }

    private static string P4Guide_FormatP4Color(P4Guide_P4HalfColor color)
    {
        switch (color)
        {
            case P4Guide_P4HalfColor.Blue:
                return "蓝";
            case P4Guide_P4HalfColor.Purple:
                return "紫";
            default:
                return "-";
        }
    }

    private static string P4Guide_FormatP4Mark(MarkType? mark)
    {
        return mark.HasValue ? mark.Value.ToString() : "-";
    }

    private static int P4Guide_RemainingMs(long expiresAt, long now)
    {
        if (expiresAt <= now)
            return 0;
        var remaining = expiresAt - now;
        return remaining > int.MaxValue ? int.MaxValue : (int)remaining;
    }

    private static string P4Guide_FormatRemainingMs(int remainingMs)
    {
        return remainingMs > 0 ? $"{remainingMs / 1000.0:F1}s" : "-";
    }

    private static bool P4Guide_IsP4ChainDebugStatus(uint statusId)
    {
        return statusId >= 5543 && statusId <= 5548;
    }

    private static bool P4Guide_IsP4LaterXStatus(uint statusId)
    {
        return statusId == 5543 || statusId == 5544 || statusId == 5545 || statusId == 5546;
    }

    private static bool P4Guide_IsP4LaterCStatus(uint statusId)
    {
        return statusId == 5547 || statusId == 5548;
    }

    private static bool P4Guide_TryGetP4BuffCategory(uint statusId, out P4Guide_P4BuffCategory category)
    {
        switch (statusId)
        {
            case 5544:
            case 5545:
            case 5546:
                category = P4Guide_P4BuffCategory.ThunderShare;
                return true;
            case 5543:
                category = P4Guide_P4BuffCategory.Petrify;
                return true;
            case 5547:
            case 5548:
                category = P4Guide_P4BuffCategory.Element;
                return true;
            default:
                category = default;
                return false;
        }
    }

    private static string P4Guide_P4BuffName(uint statusId)
    {
        switch (statusId)
        {
            case 5547:
                return "Fire";
            case 5548:
                return "Water";
            case 5545:
                return "WaterShare";
            case 5544:
                return "Thunder";
            case 5543:
                return "Petrify";
            case 5546:
                return "Accel";
            default:
                return statusId.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static bool P4Guide_TryResolveP4LaterStateFromWindow(uint statusId, int xParam, long xExpiresAt, int cParam, long cExpiresAt, long now, out int state, out string windowName, out int usedParam, out int remainingMs)
    {
        state = P4Guide_P4StateUnknown;
        windowName = "-";
        usedParam = 0;
        remainingMs = 0;
        if (P4Guide_IsP4LaterXStatus(statusId))
        {
            if (xParam == 0 || now > xExpiresAt)
                return false;
            windowName = "X";
            usedParam = xParam;
            remainingMs = P4Guide_RemainingMs(xExpiresAt, now);
            return P4Guide_TryGetP4StateValueFromParam(xParam, out state);
        }

        if (P4Guide_IsP4LaterCStatus(statusId))
        {
            if (cParam == 0 || now > cExpiresAt)
                return false;
            windowName = "C";
            usedParam = cParam;
            remainingMs = P4Guide_RemainingMs(cExpiresAt, now);
            return P4Guide_TryGetP4StateValueFromParam(cParam, out state);
        }

        return false;
    }

    private static string P4Guide_FormatP4WindowDebug(string name, int param, int remainingMs, bool active)
    {
        if (param == 0)
            return $"{name}-";
        return $"{name}{param}({(active ? P4Guide_FormatRemainingMs(remainingMs) : "-")})";
    }

    private static string P4Guide_FormatP4UsedWindowDebug(string name, int param, int remainingMs)
    {
        if (string.IsNullOrWhiteSpace(name) || name == "-")
            return "-";
        if (name == "direct")
            return "direct";
        return $"{name}{param}({P4Guide_FormatRemainingMs(remainingMs)})";
    }

    private static bool P4Guide_IsTnPartyIndex(int partyIndex)
    {
        return partyIndex >= 0 && partyIndex <= 3;
    }

    private static bool P4Guide_IsDpsPartyIndex(int partyIndex)
    {
        return partyIndex >= 4 && partyIndex <= 7;
    }

    private static string P4Guide_FormatP4Clock(P4Guide_P4ClockDirection clock)
    {
        switch (clock)
        {
            case P4Guide_P4ClockDirection.Twelve:
                return "12";
            case P4Guide_P4ClockDirection.Three:
                return "3";
            case P4Guide_P4ClockDirection.Six:
                return "6";
            case P4Guide_P4ClockDirection.Nine:
                return "9";
            default:
                return "-";
        }
    }

    private static string P4Guide_FormatP4BuffGroupKind(P4Guide_P4BuffGroupKind kind)
    {
        switch (kind)
        {
            case P4Guide_P4BuffGroupKind.A:
                return "A";
            case P4Guide_P4BuffGroupKind.B:
                return "B";
            case P4Guide_P4BuffGroupKind.C:
                return "C";
            case P4Guide_P4BuffGroupKind.D:
                return "D";
            case P4Guide_P4BuffGroupKind.E:
                return "E";
            case P4Guide_P4BuffGroupKind.F:
                return "F";
            default:
                return "-";
        }
    }

    private static float P4Guide_ClockToRadians(float clock)
    {
        return clock / 6.0f * MathF.PI;
    }

    private static Vector3 P4Guide_P4ClockPoint(Vector3 newTwelveDirection, float clock, float distance)
    {
        var rightVector = P4Guide_RightVectorFromNewTwelve(newTwelveDirection);
        var radians = P4Guide_ClockToRadians(clock);
        var direction = newTwelveDirection * MathF.Cos(radians) + rightVector * MathF.Sin(radians);
        return P4Guide_P4ArenaCenter + direction * distance;
    }

    private static P4Guide_P4ClockDirection P4Guide_RoleDefaultClock(bool isThunder, int partyIndex)
    {
        if (P4Guide_IsTnPartyIndex(partyIndex))
            return isThunder ? P4Guide_P4ClockDirection.Three : P4Guide_P4ClockDirection.Twelve;
        if (P4Guide_IsDpsPartyIndex(partyIndex))
            return isThunder ? P4Guide_P4ClockDirection.Nine : P4Guide_P4ClockDirection.Six;
        return P4Guide_P4ClockDirection.Unknown;
    }

    private static float P4Guide_ClockDirectionToClock(P4Guide_P4ClockDirection clock)
    {
        switch (clock)
        {
            case P4Guide_P4ClockDirection.Twelve:
                return 0.0f;
            case P4Guide_P4ClockDirection.Three:
                return 3.0f;
            case P4Guide_P4ClockDirection.Six:
                return 6.0f;
            case P4Guide_P4ClockDirection.Nine:
                return 9.0f;
            default:
                return 0.0f;
        }
    }

    private bool P4Guide_ApplyP4CommandMarksNoTimer(ScriptAccessory accessory, IReadOnlyList<MarkType?> marks)
    {
        if (!P4Guide_EnableP4LaterMarks)
            return false;
        P4Guide_ClearP4CommandMarksNow(accessory);
        var token = Interlocked.Increment(ref P4Guide__p4LaterMarkApplyToken);
        var generation = P4Guide__generation;
        var markSnapshot = marks == null ? Array.Empty<MarkType?>() : marks.Take(8).ToArray();
        ScriptRuntime.Run(accessory, async () =>
        {
            try
            {
                await ScriptRuntime.Delay(accessory, P4Guide_P4LaterMarkApplyDelayMs);
                if (!P4Guide_EnableP4LaterMarks || generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4 || token != Volatile.Read(ref P4Guide__p4LaterMarkApplyToken))
                    return;
                var totalCount = Math.Min(markSnapshot.Length, accessory.Data.PartyList.Count);
                for (var i = 0; i < totalCount; i++)
                {
                    if (markSnapshot[i].HasValue)
                        P4Guide_CommandMarkPartyMember(accessory, i, markSnapshot[i].Value);
                }
            }
            catch (Exception ex)
            {
                P4Guide_DebugEcho(accessory, $"P4 later mark delayed apply fail {ex.Message}");
            }
        });
        return true;
    }

    private static string P4Guide_P4MoveCallText(int state)
    {
        if (state == P4Guide_P4StateTrue)
            return "停停停";
        if (state == P4Guide_P4StateFalse)
            return "动动动";
        return null;
    }

    private static string P4Guide_FormatP4ElementCall(P4Guide_P4ElementCall call)
    {
        switch (call)
        {
            case P4Guide_P4ElementCall.FireSteel:
                return "火钢铁";
            case P4Guide_P4ElementCall.WaterMoon:
                return "水月环";
            default:
                return "-";
        }
    }

    private void P4Guide_ScheduleP4LaterGroupsIfReady(ScriptAccessory accessory)
    {
        var generation = P4Guide__generation;
        lock (P4Guide__p4Lock)
        {
            if (P4Guide__p4BuffGroupsScheduled || P4Guide__p4BuffGroupsScheduleQueued)
                return;
            if (P4Guide__p4GroupSnapshotAt <= 0 || (P4Guide__p4GroupSnapshotParam != 1121 && P4Guide__p4GroupSnapshotParam != 1122))
                return;
            if (P4Guide_BuildP4BuffGroupsLocked().Count < P4Guide_P4MaxScheduledGroupCount)
                return;
            P4Guide__p4BuffGroupsScheduleQueued = true;
        }

        ScriptRuntime.Run(accessory, async () =>
        {
            try
            {
                await ScriptRuntime.Delay(accessory, 500);
                P4Guide_FinalizeAndScheduleP4LaterGroups(accessory, generation);
            }
            catch (Exception ex)
            {
                P4Guide_DebugEcho(accessory, $"P4GROUP queue fail {ex.Message}");
            }
        });
    }

    private void P4Guide_FinalizeAndScheduleP4LaterGroups(ScriptAccessory accessory, int generation)
    {
        var groups = new List<P4Guide_P4BuffGroup>();
        lock (P4Guide__p4Lock)
        {
            if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                return;
            if (P4Guide__p4BuffGroupsScheduled)
                return;
            groups = P4Guide_BuildP4BuffGroupsLocked();
            if (groups.Count < P4Guide_P4MaxScheduledGroupCount)
            {
                P4Guide__p4BuffGroupsScheduleQueued = false;
                return;
            }

            P4Guide__p4BuffGroups.Clear();
            P4Guide__p4BuffGroups.AddRange(groups);
            P4Guide__p4BuffGroupsScheduled = true;
            P4Guide__p4BuffGroupsScheduleQueued = false;
        }

        P4Guide_DebugEcho(accessory, $"P4GROUP ready {string.Join(" ", groups.Select(P4Guide_FormatP4GroupReadyDebug))}");
        P4Guide_SendP4GroupPlanSummaries(accessory, groups, generation);
        foreach (P4Guide_P4BuffGroup group in groups)
            P4Guide_ScheduleP4BuffGroup(accessory, generation, group);
    }

    private List<P4Guide_P4BuffGroup> P4Guide_BuildP4BuffGroupsLocked()
    {
        if (P4Guide__p4GroupSnapshotAt <= 0)
            return new List<P4Guide_P4BuffGroup>();
        var snapshotAt = P4Guide__p4GroupSnapshotAt;
        var sorted = P4Guide__p4BuffRecords.Where(r => r.ExpiresAt > snapshotAt && P4Guide_TryGetP4BuffCategory(r.StatusId, out _)).Select(r => new { Record = r, SnapshotRemainingMs = (int)Math.Max(1L, r.ExpiresAt - snapshotAt), }).OrderBy(x => x.SnapshotRemainingMs).ThenBy(x => x.Record.StatusId).ThenBy(x => x.Record.PartyIndex).ToList();
        var groups = new List<P4Guide_P4BuffGroup>();
        foreach (var item in sorted)
        {
            P4Guide_P4BuffRecord record = item.Record;
            record.SnapshotRemainingMs = item.SnapshotRemainingMs;
            P4Guide_P4BuffGroup group = groups.FirstOrDefault(g => Math.Abs(g.SnapshotRemainingMs - item.SnapshotRemainingMs) <= P4Guide_P4BuffGroupToleranceMs);
            if (group == null)
            {
                group = new P4Guide_P4BuffGroup
                {
                    Category = P4Guide_TryGetP4BuffCategory(record.StatusId, out P4Guide_P4BuffCategory category) ? category : P4Guide_P4BuffCategory.Mixed,
                    DurationMs = record.DurationMs,
                    SnapshotRemainingMs = item.SnapshotRemainingMs,
                    ExpiresAt = snapshotAt + item.SnapshotRemainingMs,
                };
                groups.Add(group);
            }

            group.Records.Add(record);
            group.DurationMs = (int)Math.Round(group.Records.Average(r => r.DurationMs));
            group.SnapshotRemainingMs = (int)Math.Round(group.Records.Average(r => r.SnapshotRemainingMs));
            group.ExpiresAt = snapshotAt + group.SnapshotRemainingMs;
            group.Category = P4Guide_ResolveP4BuffGroupCategory(group.Records);
        }

        groups = groups.OrderBy(g => g.SnapshotRemainingMs).Take(P4Guide_P4MaxScheduledGroupCount).ToList();
        for (var i = 0; i < groups.Count; i++)
            groups[i].Kind = (P4Guide_P4BuffGroupKind)(i + 1);
        return groups;
    }

    private static P4Guide_P4BuffCategory P4Guide_ResolveP4BuffGroupCategory(IReadOnlyList<P4Guide_P4BuffRecord> records)
    {
        var categories = records.Select(r => P4Guide_TryGetP4BuffCategory(r.StatusId, out P4Guide_P4BuffCategory category) ? category : P4Guide_P4BuffCategory.Mixed).Distinct().ToList();
        return categories.Count == 1 ? categories[0] : P4Guide_P4BuffCategory.Mixed;
    }

    private static string P4Guide_FormatP4GroupReadyDebug(P4Guide_P4BuffGroup group)
    {
        return $"{P4Guide_FormatP4BuffGroupKind(group.Kind)}:{group.Category}:{group.Records.Count} snap={P4Guide_FormatRemainingMs(group.SnapshotRemainingMs)} now={P4Guide_FormatRemainingMs(P4Guide_RemainingMs(group.ExpiresAt, P4Guide_NowMs()))} ids={P4Guide_FormatP4GroupStatusIds(group)} dur={P4Guide_FormatP4GroupDurations(group)}";
    }

    private static string P4Guide_FormatP4GroupStatusIds(P4Guide_P4BuffGroup group)
    {
        return string.Join("/", group.Records.Select(r => r.StatusId).Distinct().OrderBy(id => id).Select(P4Guide_P4BuffName));
    }

    private static string P4Guide_FormatP4GroupDurations(P4Guide_P4BuffGroup group)
    {
        var durations = group.Records.Select(r => r.DurationMs).Where(ms => ms > 0).Distinct().OrderBy(ms => ms).Select(P4Guide_FormatRemainingMs).ToList();
        return durations.Count > 0 ? string.Join("/", durations) : "-";
    }

    private void P4Guide_ScheduleP4BuffGroup(ScriptAccessory accessory, int generation, P4Guide_P4BuffGroup group)
    {
        var triggerRemainingMs = P4Guide_P4GroupTriggerRemainingMs(group.Kind);
        if (triggerRemainingMs <= 0)
            return;
        var delayMs = (int)Math.Max(0L, group.ExpiresAt - P4Guide_NowMs() - triggerRemainingMs);
        ScriptRuntime.Run(accessory, async () =>
        {
            try
            {
                await ScriptRuntime.Delay(accessory, delayMs);
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                P4Guide_ExecuteP4BuffGroup(accessory, generation, group.Kind);
            }
            catch (Exception ex)
            {
                P4Guide_DebugEcho(accessory, $"P4GROUP {P4Guide_FormatP4BuffGroupKind(group.Kind)} delayed fail {ex.Message}");
            }
        });
    }

    private static int P4Guide_P4GroupTriggerRemainingMs(P4Guide_P4BuffGroupKind kind)
    {
        switch (kind)
        {
            case P4Guide_P4BuffGroupKind.A:
                return 6500;
            case P4Guide_P4BuffGroupKind.B:
                return 4900;
            case P4Guide_P4BuffGroupKind.C:
                return 6000;
            case P4Guide_P4BuffGroupKind.D:
                return 8500;
            case P4Guide_P4BuffGroupKind.E:
                return 5500;
            case P4Guide_P4BuffGroupKind.F:
                return 4900;
            default:
                return 0;
        }
    }

    private void P4Guide_ExecuteP4BuffGroup(ScriptAccessory accessory, int generation, P4Guide_P4BuffGroupKind kind)
    {
        P4Guide_P4BuffGroup group = null;
        Vector3 newTwelveDirection;
        lock (P4Guide__p4Lock)
        {
            group = P4Guide__p4BuffGroups.FirstOrDefault(g => g.Kind == kind);
            newTwelveDirection = P4Guide_DefaultNorth;
            if (kind == P4Guide_P4BuffGroupKind.F)
                P4Guide__p4FGroupStartedAt = P4Guide_NowMs();
        }

        if (group == null)
        {
            P4Guide_DebugEcho(accessory, $"P4GROUP {P4Guide_FormatP4BuffGroupKind(kind)} missing");
            return;
        }

        P4Guide_DebugEcho(accessory, $"P4GROUP {P4Guide_FormatP4BuffGroupKind(kind)} fire records={P4Guide_FormatP4GroupRecords(group)}");
        switch (kind)
        {
            case P4Guide_P4BuffGroupKind.A:
                P4Guide_ExecuteP4ThunderShareGroup(accessory, generation, group, newTwelveDirection, 8.0f, 4000, "P4_A", false, 0);
                break;
            case P4Guide_P4BuffGroupKind.B:
                P4Guide_ApplyP4PetrifyGroupMarks(accessory, group);
                break;
            case P4Guide_P4BuffGroupKind.C:
                P4Guide_ExecuteP4ElementGroup(accessory, group, newTwelveDirection, P4Guide_P4BuffGroupKind.C, 5500);
                break;
            case P4Guide_P4BuffGroupKind.D:
                P4Guide_ExecuteP4GroupD(accessory, generation, group, newTwelveDirection);
                break;
            case P4Guide_P4BuffGroupKind.E:
                P4Guide_ApplyP4PetrifyGroupMarks(accessory, group);
                break;
            case P4Guide_P4BuffGroupKind.F:
                P4Guide_ExecuteP4ElementGroup(accessory, group, newTwelveDirection, P4Guide_P4BuffGroupKind.F, 4500);
                P4Guide_TryDrawP4FinalSafe(accessory, generation);
                break;
        }
    }

    private static string P4Guide_FormatP4GroupRecords(P4Guide_P4BuffGroup group)
    {
        return string.Join(" ", group.Records.OrderBy(r => r.PartyIndex).ThenBy(r => r.StatusId).Select(r => $"{P4Guide_PartyPriorityLabel(r.PartyIndex)}:{P4Guide_P4BuffName(r.StatusId)}={r.State}/{P4Guide_FormatRemainingMs(P4Guide_RemainingMs(r.ExpiresAt, P4Guide_NowMs()))}"));
    }

    private bool P4Guide_TryGetP4ThunderState(IReadOnlyList<P4Guide_P4BuffRecord> records, int partyIndex, out bool isThunder)
    {
        isThunder = false;
        P4Guide_P4BuffRecord thunder = records.FirstOrDefault(r => r.PartyIndex == partyIndex && r.StatusId == 5544);
        if (thunder != null)
        {
            if (thunder.State == P4Guide_P4StateTrue)
            {
                isThunder = true;
                return true;
            }

            if (thunder.State == P4Guide_P4StateFalse)
            {
                isThunder = false;
                return true;
            }
        }

        P4Guide_P4BuffRecord waterShare = records.FirstOrDefault(r => r.PartyIndex == partyIndex && r.StatusId == 5545);
        if (waterShare != null)
        {
            if (waterShare.State == P4Guide_P4StateTrue)
            {
                isThunder = false;
                return true;
            }

            if (waterShare.State == P4Guide_P4StateFalse)
            {
                isThunder = true;
                return true;
            }
        }

        return false;
    }

    private bool P4Guide_TryGetP4AccelCall(IReadOnlyList<P4Guide_P4BuffRecord> records, int partyIndex, out string call)
    {
        call = null;
        P4Guide_P4BuffRecord accel = records.FirstOrDefault(r => r.PartyIndex == partyIndex && r.StatusId == 5546);
        if (accel == null)
            return false;
        call = P4Guide_P4MoveCallText(accel.State);
        return !string.IsNullOrWhiteSpace(call);
    }

    private void P4Guide_SendP4GroupPlanSummaries(ScriptAccessory accessory, IReadOnlyList<P4Guide_P4BuffGroup> groups, int generation)
    {
        if (groups == null || P4Guide_PlanMessageMode == P4Guide_P4PlanMessageMode.Off)
            return;
        var messages = new List<string>();
        P4Guide_AddP4RoundPlanSummary(accessory, messages, "\u7b2c\u4e00\u8f6e", groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.A), groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.B), groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.C));
        messages.Add("---------------");
        P4Guide_AddP4RoundPlanSummary(accessory, messages, "\u7b2c\u4e8c\u8f6e", groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.D), groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.E), groups.FirstOrDefault(g => g.Kind == P4Guide_P4BuffGroupKind.F));
        P4Guide_SendP4PlanMessages(accessory, messages, generation);
    }

    private void P4Guide_AddP4RoundPlanSummary(ScriptAccessory accessory, List<string> messages, string roundLabel, P4Guide_P4BuffGroup thunderGroup, P4Guide_P4BuffGroup petrifyGroup, P4Guide_P4BuffGroup elementGroup)
    {
        if (messages == null)
            return;
        P4Guide_AddP4ThunderSharePlanSummary(accessory, messages, thunderGroup, roundLabel);
        P4Guide_AddP4PetrifyPlanSummary(accessory, messages, petrifyGroup, roundLabel);
        P4Guide_AddP4ElementPlanSummary(messages, elementGroup, roundLabel);
    }

    private void P4Guide_AddP4ThunderSharePlanSummary(ScriptAccessory accessory, List<string> messages, P4Guide_P4BuffGroup group, string roundLabel)
    {
        if (messages == null || group == null)
            return;
        var accelParts = new List<string>();
        var accelStop = new List<string>();
        var accelMove = new List<string>();
        var thunder = new List<string>();
        var records = group.Records;
        for (var i = 0; i < 8; i++)
        {
            P4Guide_P4BuffRecord accel = records.FirstOrDefault(r => r.PartyIndex == i && r.StatusId == 5546);
            if (accel != null)
            {
                if (accel.State == P4Guide_P4StateTrue)
                    accelStop.Add(P4Guide_PartyMemberJobName(accessory, i));
                else if (accel.State == P4Guide_P4StateFalse)
                    accelMove.Add(P4Guide_PartyMemberJobName(accessory, i));
            }

            if (P4Guide_TryGetP4ThunderState(records, i, out var isThunder) && isThunder)
                thunder.Add(P4Guide_PartyMemberJobName(accessory, i));
        }

        if (accelMove.Count > 0)
            accelParts.Add($"{string.Join("\uff0c", accelMove)} \u52a8\u52a8\u52a8");
        if (accelStop.Count > 0)
            accelParts.Add($"{string.Join("\uff0c", accelStop)} \u505c\u505c\u505c");
        if (accelParts.Count > 0)
            messages.Add($"{roundLabel}\uff1a{string.Join("    ", accelParts)}");
        if (thunder.Count > 0)
            messages.Add($"{roundLabel}\uff1a{string.Join(" ", thunder)} \u96f7\u5206\u6563");
    }

    private void P4Guide_AddP4PetrifyPlanSummary(ScriptAccessory accessory, List<string> messages, P4Guide_P4BuffGroup group, string roundLabel)
    {
        if (messages == null || group == null)
            return;
        var faceOut = new List<string>();
        var faceEachOther = new List<string>();
        foreach (P4Guide_P4BuffRecord record in group.Records.Where(r => r.StatusId == 5543).OrderBy(r => r.PartyIndex))
        {
            if (record.State == P4Guide_P4StateTrue)
                faceOut.Add(P4Guide_PartyMemberJobName(accessory, record.PartyIndex));
            else if (record.State == P4Guide_P4StateFalse)
                faceEachOther.Add(P4Guide_PartyMemberJobName(accessory, record.PartyIndex));
        }

        if (faceOut.Count > 0)
            messages.Add($"{roundLabel}\uff1a{string.Join(" ", faceOut)} \u80cc\u5bf9");
        if (faceEachOther.Count > 0)
            messages.Add($"{roundLabel}\uff1a{string.Join(" ", faceEachOther)} \u6b63\u5bf9");
    }

    private void P4Guide_AddP4ElementPlanSummary(List<string> messages, P4Guide_P4BuffGroup group, string roundLabel)
    {
        if (messages == null || group == null)
            return;
        P4Guide_P4ElementCall call = P4Guide_ResolveP4ElementCallFromRecords(group.Records);
        if (call == P4Guide_P4ElementCall.FireSteel)
            messages.Add($"{roundLabel}\uff1a\u5168\u4f53\u94a2\u94c1");
        else if (call == P4Guide_P4ElementCall.WaterMoon)
            messages.Add($"{roundLabel}\uff1a\u5168\u4f53\u6708\u73af");
    }

    private void P4Guide_SendP4PlanMessages(ScriptAccessory accessory, IReadOnlyList<string> messages, int generation)
    {
        if (messages == null || messages.Count == 0)
            return;
        switch (P4Guide_PlanMessageMode)
        {
            case P4Guide_P4PlanMessageMode.Party:
                P4Guide_SendP4PartyMessages(accessory, messages, generation);
                break;
            case P4Guide_P4PlanMessageMode.Echo:
                P4Guide_SendP4EchoMessages(accessory, messages, generation);
                break;
        }
    }

    private void P4Guide_SendP4PartyMessages(ScriptAccessory accessory, IReadOnlyList<string> messages, int generation)
    {
        if (messages == null || messages.Count == 0)
            return;
        ScriptRuntime.Run(accessory, async () =>
        {
            for (var i = 0; i < messages.Count; i++)
            {
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                accessory.Method.SendChat($"/p {messages[i]}");
                if (i + 1 < messages.Count)
                    await ScriptRuntime.Delay(accessory, 150);
            }
        });
    }

    private void P4Guide_SendP4EchoMessages(ScriptAccessory accessory, IReadOnlyList<string> messages, int generation)
    {
        if (messages == null || messages.Count == 0)
            return;
        ScriptRuntime.Run(accessory, async () =>
        {
            for (var i = 0; i < messages.Count; i++)
            {
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                accessory.Method.SendChat($"/e {messages[i]}");
                if (i + 1 < messages.Count)
                    await ScriptRuntime.Delay(accessory, 150);
            }
        });
    }

    private void P4Guide_ExecuteP4ThunderShareGroup(ScriptAccessory accessory, int generation, P4Guide_P4BuffGroup group, Vector3 newTwelveDirection, float distance, int duration, string drawName, bool sendAccelParty, int delay)
    {
        var records = group.Records;
        var targets = new Vector3[8];
        var marks = new MarkType? [8];
        var thunderPlayers = new List<int>();
        var partyMessages = new List<string>();
        for (var i = 0; i < 8; i++)
        {
            var hasThunderState = P4Guide_TryGetP4ThunderState(records, i, out var isThunder);
            if (isThunder)
            {
                thunderPlayers.Add(i);
                partyMessages.Add($"{P4Guide_PartyPriorityLabel(i)}{P4Guide_PartyMemberJobName(accessory, i)}\u96f7\u5206\u6563");
            }

            P4Guide_P4ClockDirection clock = P4Guide_RoleDefaultClock(isThunder, i);
            targets[i] = P4Guide_P4ClockPoint(newTwelveDirection, P4Guide_ClockDirectionToClock(clock), distance);
            if (P4Guide_TryGetP4AccelCall(records, i, out var accelCall))
                partyMessages.Add($"{P4Guide_PartyPriorityLabel(i)}{P4Guide_PartyMemberJobName(accessory, i)}{accelCall}");
            P4Guide_DebugEcho(accessory, $"P4{P4Guide_FormatP4BuffGroupKind(group.Kind)} MOVE {P4Guide_PartyPriorityLabel(i)} thunder={(hasThunderState ? isThunder.ToString() : "-")} accel={(P4Guide_TryGetP4AccelCall(records, i, out var c) ? c : "-")} clock={P4Guide_FormatP4Clock(clock)} target={P4Guide_FormatPosition(targets[i])}");
        }

        for (var i = 0; i < thunderPlayers.Count && i < 2; i++)
            marks[thunderPlayers[i]] = i == 0 ? MarkType.Attack1 : MarkType.Attack2;
        if (P4Guide_ApplyP4CommandMarksNoTimer(accessory, marks))
            P4Guide_ScheduleP4CommandMarkClear(accessory, generation, P4Guide_P4LaterMarkApplyDelayMs + 4000);
        if (sendAccelParty)
            P4Guide_SendP4PartyCalloutsSimple(accessory, partyMessages, generation);
        var myIndex = P4Guide_GetMyIndex(accessory);
        if (myIndex >= 0 && myIndex < 8)
        {
            var hasThunderState = P4Guide_TryGetP4ThunderState(records, myIndex, out var isThunder);
            var parts = new List<string>
            {
                isThunder ? "钢铁" : "分摊"
            };
            if (P4Guide_TryGetP4AccelCall(records, myIndex, out var accelCall))
                parts.Add(accelCall);
            P4Guide_Alert(string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p))));
            if (hasThunderState || P4Guide_IsTnPartyIndex(myIndex) || P4Guide_IsDpsPartyIndex(myIndex))
                P4Guide_DrawP4SelfGuide(accessory, $"{P4Guide_DrawPrefix}_{drawName}_Guide", $"{P4Guide_DrawPrefix}_{drawName}_Target", targets[myIndex], duration, delay);
        }
    }

    private void P4Guide_SendP4PartyCalloutsSimple(ScriptAccessory accessory, IReadOnlyList<string> messages, int generation)
    {
        if (P4Guide_PlanMessageMode != P4Guide_P4PlanMessageMode.Party || messages == null || messages.Count == 0)
            return;
        ScriptRuntime.Run(accessory, async () =>
        {
            for (var i = 0; i < messages.Count; i++)
            {
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                accessory.Method.SendChat($"/p {messages[i]}");
                if (i + 1 < messages.Count)
                    await ScriptRuntime.Delay(accessory, 150);
            }
        });
    }

    private void P4Guide_DrawP4SelfGuide(ScriptAccessory accessory, string guideName, string targetName, Vector3 target, int duration, int delay = 0)
    {
        P4Guide_DrawGuide(accessory, guideName, target, duration, delay);
        P4Guide_DrawStaticCircle(accessory, targetName, target, 0.25f, duration, UnifiedGuidanceColor);

    }

    private void P4Guide_ApplyP4PetrifyGroupMarks(ScriptAccessory accessory, P4Guide_P4BuffGroup group)
    {
        if (!P4Guide_EnableP4LaterMarks)
            return;
        var petrifies = group.Records.Where(r => r.StatusId == 5543).OrderBy(r => r.PartyIndex).ToList();
        var marks = new MarkType? [8];
        for (var i = 0; i < petrifies.Count && i < 2; i++)
        {
            P4Guide_P4BuffRecord record = petrifies[i];
            marks[record.PartyIndex] = record.State == P4Guide_P4StateTrue ? (i == 0 ? MarkType.Stop1 : MarkType.Stop2) : (i == 0 ? MarkType.Bind1 : MarkType.Bind2);
        }

        if (P4Guide_ApplyP4CommandMarksNoTimer(accessory, marks))
            P4Guide_ScheduleP4CommandMarkClear(accessory, P4Guide__generation, P4Guide_P4LaterMarkApplyDelayMs + 4000);
    }

    private void P4Guide_ExecuteP4ElementGroup(ScriptAccessory accessory, P4Guide_P4BuffGroup group, Vector3 newTwelveDirection, P4Guide_P4BuffGroupKind kind, int duration)
    {
        P4Guide_P4ElementCall call = P4Guide_ResolveP4ElementCallFromRecords(group.Records);
        if (kind == P4Guide_P4BuffGroupKind.C)
            P4Guide__p4CElementCall = call;
        if (kind == P4Guide_P4BuffGroupKind.F)
            P4Guide__p4FElementCall = call;
        var text = call == P4Guide_P4ElementCall.FireSteel ? "场中集合钢铁" : call == P4Guide_P4ElementCall.WaterMoon ? "场中集合月环" : null;
        if (!string.IsNullOrWhiteSpace(text))
            P4Guide_QTTS(text);
        P4Guide_DrawP4SelfGuide(accessory, $"{P4Guide_DrawPrefix}_P4_{P4Guide_FormatP4BuffGroupKind(kind)}_Center_Guide", $"{P4Guide_DrawPrefix}_P4_{P4Guide_FormatP4BuffGroupKind(kind)}_Center_Target", P4Guide_P4ArenaCenter, duration);
        P4Guide_DebugEcho(accessory, $"P4{P4Guide_FormatP4BuffGroupKind(kind)} ELEM result={P4Guide_FormatP4ElementCall(call)} records={P4Guide_FormatP4GroupRecords(group)}");
    }

    private P4Guide_P4ElementCall P4Guide_ResolveP4ElementCallFromRecords(IReadOnlyList<P4Guide_P4BuffRecord> records)
    {
        P4Guide_P4BuffRecord record = records.Where(r => r.StatusId == 5547 || r.StatusId == 5548).OrderBy(r => r.PartyIndex).ThenBy(r => r.StatusId).FirstOrDefault();
        if (record == null)
            return P4Guide_P4ElementCall.Unknown;
        if (record.StatusId == 5547)
            return record.State == P4Guide_P4StateTrue ? P4Guide_P4ElementCall.FireSteel : P4Guide_P4ElementCall.WaterMoon;
        return record.State == P4Guide_P4StateFalse ? P4Guide_P4ElementCall.FireSteel : P4Guide_P4ElementCall.WaterMoon;
    }

    private void P4Guide_ExecuteP4GroupD(ScriptAccessory accessory, int generation, P4Guide_P4BuffGroup group, Vector3 newTwelveDirection)
    {
        var startedAt = P4Guide_NowMs();
        var firstDistance = P4Guide__p4CElementCall == P4Guide_P4ElementCall.WaterMoon ? 3.0f : 8.0f;
        P4Guide_ExecuteP4ThunderShareGroup(accessory, generation, group, newTwelveDirection, firstDistance, 5000, "P4_D_First", false, 0);
        ScriptRuntime.Run(accessory, async () =>
        {
            await ScriptRuntime.Delay(accessory, 5000);
            var deadline = P4Guide_NowMs() + 1500;
            while (P4Guide_NowMs() < deadline)
            {
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                if (P4Guide_CountP4Dangers(P4Guide_P4DangerShape.Fan, startedAt) >= 2)
                    break;
                await ScriptRuntime.Delay(accessory, 100);
            }

            if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                return;
            P4Guide_DrawP4GroupDSafe(accessory, group, newTwelveDirection, startedAt);
        });
    }

    private void P4Guide_DrawP4GroupDSafe(ScriptAccessory accessory, P4Guide_P4BuffGroup group, Vector3 newTwelveDirection, long minCapturedAt)
    {
        var safeByRoleClock = P4Guide_FindSafeHalfClockByQuadrant(newTwelveDirection, minCapturedAt);
        var myIndex = P4Guide_GetMyIndex(accessory);
        if (myIndex < 0 || myIndex >= 8)
            return;
        P4Guide_TryGetP4ThunderState(group.Records, myIndex, out var isThunder);
        var baseClock = P4Guide_ClockDirectionToClock(P4Guide_RoleDefaultClock(isThunder, myIndex));
        var targetClock = safeByRoleClock.ContainsKey(baseClock) ? safeByRoleClock[baseClock] : baseClock;
        var target = P4Guide_P4ClockPoint(newTwelveDirection, targetClock, 8.0f);
        P4Guide_DrawP4SelfGuide(accessory, $"{P4Guide_DrawPrefix}_P4_D_Safe_Guide", $"{P4Guide_DrawPrefix}_P4_D_Safe_Target", target, 3000);
        P4Guide_DebugEcho(accessory, $"P4D SAFE my={P4Guide_PartyPriorityLabel(myIndex)} base={baseClock:F1} safe={targetClock:F1} target={P4Guide_FormatPosition(target)}");
    }

    private int P4Guide_CountP4Dangers(P4Guide_P4DangerShape shape, long minCapturedAt)
    {
        lock (P4Guide__p4Lock)
        {
            return P4Guide__p4DangerRecords.Count(r => r.Shape == shape && r.CapturedAt >= minCapturedAt);
        }
    }

    private List<P4Guide_P4DangerRecord> P4Guide_GetP4RecentDangers(P4Guide_P4DangerShape shape, int count, int lookbackMs, long minCapturedAt = 0)
    {
        var now = P4Guide_NowMs();
        lock (P4Guide__p4Lock)
        {
            return P4Guide__p4DangerRecords.Where(r => r.Shape == shape && r.CapturedAt >= minCapturedAt && now - r.CapturedAt <= lookbackMs).OrderByDescending(r => r.CapturedAt).Take(count).OrderBy(r => r.CapturedAt).ToList();
        }
    }

    private Dictionary<float, float> P4Guide_FindSafeHalfClockByQuadrant(Vector3 newTwelveDirection, long minCapturedAt)
    {
        var dangers = P4Guide_GetP4RecentDangers(P4Guide_P4DangerShape.Fan, 2, P4Guide_P4DFanLookbackMs, minCapturedAt);
        var result = new Dictionary<float, float>();
        var candidates = new Dictionary<float, float[]>
        {
            {
                0.0f,
                new[]
                {
                    11.5f,
                    12.5f
                }
            },
            {
                3.0f,
                new[]
                {
                    2.5f,
                    3.5f
                }
            },
            {
                6.0f,
                new[]
                {
                    5.5f,
                    6.5f
                }
            },
            {
                9.0f,
                new[]
                {
                    8.5f,
                    9.5f
                }
            },
        };
        foreach (var pair in candidates)
        {
            var safeClock = pair.Value.FirstOrDefault(clock => P4Guide_IsPointSafeForDangers(P4Guide_P4ClockPoint(newTwelveDirection, clock, 8.0f), dangers));
            result[pair.Key] = safeClock == 0.0f && pair.Key != 0.0f ? pair.Key : safeClock;
        }

        return result;
    }

    private bool P4Guide_TryDrawP4FinalSafe(ScriptAccessory accessory, int generation)
    {
        long startedAt;
        Vector3 newTwelveDirection;
        P4Guide_P4ElementCall call;
        List<P4Guide_P4DangerRecord> dangers;
        lock (P4Guide__p4Lock)
        {
            if (P4Guide__p4FGroupDangerDrawn || P4Guide__p4FGroupStartedAt <= 0)
                return false;
            startedAt = P4Guide__p4FGroupStartedAt;
            newTwelveDirection = P4Guide_DefaultNorth;
            call = P4Guide__p4FElementCall;
            var rects = P4Guide__p4DangerRecords.Where(r => r.Shape == P4Guide_P4DangerShape.Rect && r.CapturedAt >= startedAt).OrderBy(r => r.CapturedAt).Take(2).ToList();
            var fans = P4Guide__p4DangerRecords.Where(r => r.Shape == P4Guide_P4DangerShape.Fan && r.CapturedAt >= startedAt).OrderBy(r => r.CapturedAt).Take(2).ToList();
            if (rects.Count < 2 || fans.Count < 2)
                return false;
            dangers = rects.Concat(fans).ToList();
        }

        var finalQuadrants = new[]
        {
            new[]
            {
                11.5f,
                12.5f
            },
            new[]
            {
                2.5f,
                3.5f
            },
            new[]
            {
                5.5f,
                6.5f
            },
            new[]
            {
                8.5f,
                9.5f
            },
        };
        var safeClocks = new List<float>();
        foreach (var quadrant in finalQuadrants)
        {
            var safeClock = quadrant.FirstOrDefault(clock => P4Guide_IsPointSafeForDangers(P4Guide_P4ClockPoint(newTwelveDirection, clock, 3.0f), dangers) && P4Guide_IsPointSafeForDangers(P4Guide_P4ClockPoint(newTwelveDirection, clock, 8.0f), dangers));
            if (safeClock > 0.0f)
                safeClocks.Add(safeClock);
            if (safeClocks.Count >= 2)
                break;
        }

        if (safeClocks.Count < 2)
        {
            P4Guide_DebugEcho(accessory, $"P4F FINAL no-safe dangers={P4Guide_FormatP4Dangers(dangers)} safe={string.Join(",", safeClocks.Select(c => c.ToString("F1", CultureInfo.InvariantCulture)))}");
            return false;
        }

        lock (P4Guide__p4Lock)
        {
            if (P4Guide__p4FGroupDangerDrawn || generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                return false;
            P4Guide__p4FGroupDangerDrawn = true;
        }

        var myIndex = P4Guide_GetMyIndex(accessory);
        var distance = call == P4Guide_P4ElementCall.WaterMoon ? 3.0f : 8.0f;
        if (myIndex >= 0 && myIndex < 8)
        {
            var targetClock = myIndex < 4 ? safeClocks[0] : safeClocks[1];
            var target = P4Guide_P4ClockPoint(newTwelveDirection, targetClock, distance);
            P4Guide_DrawP4SelfGuide(accessory, $"{P4Guide_DrawPrefix}_P4_F_Final_Guide", $"{P4Guide_DrawPrefix}_P4_F_Final_Target", target, 5000);
            P4Guide_DebugEcho(accessory, $"P4F FINAL my={P4Guide_PartyPriorityLabel(myIndex)} clock={targetClock:F1} dist={distance:F1} target={P4Guide_FormatPosition(target)} call={P4Guide_FormatP4ElementCall(call)} dangers={P4Guide_FormatP4Dangers(dangers)}");
        }

        return true;
    }

    private static bool P4Guide_IsPointSafeForDangers(Vector3 point, IReadOnlyList<P4Guide_P4DangerRecord> dangers)
    {
        return dangers == null || dangers.All(danger => !P4Guide_IsPointInP4Danger(point, danger));
    }

    private static bool P4Guide_IsPointInP4Danger(Vector3 point, P4Guide_P4DangerRecord danger)
    {
        return danger.Shape == P4Guide_P4DangerShape.Rect ? P4Guide_IsPointInP4RectDanger(point, danger) : P4Guide_IsPointInP4FanDanger(point, danger);
    }

    private static bool P4Guide_IsPointInP4RectDanger(Vector3 point, P4Guide_P4DangerRecord danger)
    {
        var forward = new Vector3(MathF.Sin(danger.Rotation), 0.0f, MathF.Cos(danger.Rotation));
        var right = new Vector3(forward.Z, 0.0f, -forward.X);
        var delta = new Vector3(point.X - danger.Position.X, 0.0f, point.Z - danger.Position.Z);
        var along = delta.X * forward.X + delta.Z * forward.Z;
        var side = delta.X * right.X + delta.Z * right.Z;
        return along >= -0.25f && along <= P4Guide_P4RectDangerLength + 0.25f && MathF.Abs(side) <= P4Guide_P4RectDangerWidth / 2.0f + 0.25f;
    }

    private static bool P4Guide_IsPointInP4FanDanger(Vector3 point, P4Guide_P4DangerRecord danger)
    {
        var delta = new Vector3(point.X - danger.Position.X, 0.0f, point.Z - danger.Position.Z);
        var distance = MathF.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
        if (distance > P4Guide_P4FanDangerRadius + 0.25f)
            return false;
        if (distance < 0.001f)
            return true;
        var forward = new Vector3(MathF.Sin(danger.Rotation), 0.0f, MathF.Cos(danger.Rotation));
        var dot = (delta.X * forward.X + delta.Z * forward.Z) / distance;
        var limit = MathF.Cos(P4Guide_P4FanDangerRadian / 2.0f + 0.02f);
        return dot >= limit;
    }

    private static string P4Guide_FormatP4Dangers(IReadOnlyList<P4Guide_P4DangerRecord> dangers)
    {
        if (dangers == null || dangers.Count == 0)
            return "-";
        return string.Join(",", dangers.Select(d => $"{d.ActionId}/{d.Shape}@{P4Guide_FormatPosition(d.Position)}/{d.Rotation:F2}"));
    }

    private static bool P4Guide_TryConvertToUInt(object value, out uint result)
    {
        result = 0;
        if (value == null)
            return false;
        switch (value)
        {
            case byte v:
                result = v;
                return true;
            case ushort v:
                result = v;
                return true;
            case uint v:
                result = v;
                return true;
            case int v when v >= 0:
                result = (uint)v;
                return true;
            case long v when v >= 0 && v <= uint.MaxValue:
                result = (uint)v;
                return true;
            case string s:
                return P4Guide_TryParseUInt(s, out result);
        }

        try
        {
            if (value is IConvertible convertible)
            {
                result = convertible.ToUInt32(CultureInfo.InvariantCulture);
                return true;
            }
        }
        catch
        {
            result = 0;
        }

        return false;
    }

    private static object P4Guide_ReadPropertyValue(object value, string propertyName)
    {
        if (value == null)
            return null;
        var property = value.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        return property?.GetValue(value);
    }

    private static bool P4Guide_TryReadUIntProperty(object value, string propertyName, out uint result)
    {
        result = 0;
        var propertyValue = P4Guide_ReadPropertyValue(value, propertyName);
        return P4Guide_TryConvertToUInt(propertyValue, out result);
    }

    private static bool P4Guide_TryExtractClassJobRowId(object value, out uint rowId)
    {
        rowId = 0;
        if (value == null)
            return false;
        if (P4Guide_TryConvertToUInt(value, out rowId))
            return true;
        if (P4Guide_TryReadUIntProperty(value, "RowId", out rowId) || P4Guide_TryReadUIntProperty(value, "Id", out rowId) || P4Guide_TryReadUIntProperty(value, "ID", out rowId))
            return true;
        var nestedValue = P4Guide_ReadPropertyValue(value, "Value");
        return nestedValue != null && !ReferenceEquals(nestedValue, value) && P4Guide_TryExtractClassJobRowId(nestedValue, out rowId);
    }

    private static bool P4Guide_TryGetPartyMemberClassJobRowId(ScriptAccessory accessory, int partyIndex, out uint rowId)
    {
        rowId = 0;
        if (partyIndex < 0 || partyIndex >= accessory.Data.PartyList.Count)
            return false;
        var obj = accessory.Data.Objects.SearchById(accessory.Data.PartyList[partyIndex]);
        if (obj == null)
            return false;
        if (P4Guide_TryReadUIntProperty(obj, "ClassJobId", out rowId) || P4Guide_TryReadUIntProperty(obj, "ClassJobID", out rowId))
            return true;
        return P4Guide_TryExtractClassJobRowId(P4Guide_ReadPropertyValue(obj, "ClassJob"), out rowId);
    }

    private static string P4Guide_PartyMemberJobName(ScriptAccessory accessory, int partyIndex)
    {
        return P4Guide_TryGetPartyMemberClassJobRowId(accessory, partyIndex, out var rowId) ? P4Guide_JobShortName(rowId) : "未知职业";
    }

    private static string P4Guide_JobShortName(uint classJobRowId)
    {
        switch (classJobRowId)
        {
            case 1:
                return "剑术";
            case 2:
                return "格斗";
            case 3:
                return "斧术";
            case 4:
                return "枪术";
            case 5:
                return "弓术";
            case 6:
                return "幻术";
            case 7:
                return "咒术";
            case 19:
                return "骑士";
            case 20:
                return "武僧";
            case 21:
                return "战士";
            case 22:
                return "龙骑";
            case 23:
                return "诗人";
            case 24:
                return "白魔";
            case 25:
                return "黑魔";
            case 26:
                return "秘术";
            case 27:
                return "召唤";
            case 28:
                return "学者";
            case 29:
                return "双剑";
            case 30:
                return "忍者";
            case 31:
                return "机工";
            case 32:
                return "暗骑";
            case 33:
                return "占星";
            case 34:
                return "武士";
            case 35:
                return "赤魔";
            case 36:
                return "青魔";
            case 37:
                return "绝枪";
            case 38:
                return "舞者";
            case 39:
                return "钐镰";
            case 40:
                return "贤者";
            case 41:
                return "蝰蛇";
            case 42:
                return "绘灵";
            default:
                return "未知";
        }
    }

    private MarkType? [] P4Guide_BuildP4CommandMarks(IReadOnlyList<P4Guide_P4HalfSide> sides)
    {
        var marks = new MarkType? [8];
        var leftCount = 0;
        var rightCount = 0;
        for (var i = 0; i < marks.Length && i < sides.Count; i++)
        {
            if (sides[i] == P4Guide_P4HalfSide.Left && leftCount < P4Guide_P4LeftMarks.Length)
            {
                marks[i] = P4Guide_P4LeftMarks[leftCount];
                leftCount++;
            }
            else if (sides[i] == P4Guide_P4HalfSide.Right && rightCount < P4Guide_P4RightMarks.Length)
            {
                marks[i] = P4Guide_P4RightMarks[rightCount];
                rightCount++;
            }
        }

        return marks;
    }

    private void P4Guide_ApplyP4CommandMarks(ScriptAccessory accessory, IReadOnlyList<MarkType?> marks)
    {
        if (!P4Guide_EnableP4HotpotMarks)
            return;
        P4Guide_CommandMarkClear(accessory);
        var totalCount = Math.Min(marks.Count, accessory.Data.PartyList.Count);
        for (var i = 0; i < totalCount; i++)
        {
            if (marks[i].HasValue)
                P4Guide_CommandMarkPartyMember(accessory, i, marks[i].Value);
        }

        P4Guide_ScheduleP4CommandMarkClear(accessory, P4Guide__generation, P4Guide_P4GuideDurationMs);
    }

    private void P4Guide_DebugP4Resolve(ScriptAccessory accessory, int[, ] states, IReadOnlyList<P4Guide_P4HalfSide> sides, IReadOnlyList<P4Guide_P4HalfColor> colors, IReadOnlyList<MarkType?> marks, int fourthParam, P4Guide_P4HalfSide sourceSide, P4Guide_P4HalfColor leftColor, P4Guide_P4HalfColor rightColor, Vector3 newTwelveDirection, Vector3 l1, Vector3 r1)
    {
        if (!P4Guide_DeveloperMode)
            return;
        P4Guide_DebugEcho(accessory, $"P4一运结算 fourthParam={fourthParam} sourceSide={P4Guide_FormatP4Side(sourceSide)} left={P4Guide_FormatP4Color(leftColor)} right={P4Guide_FormatP4Color(rightColor)} new12={P4Guide_FormatPosition(newTwelveDirection)} L1={P4Guide_FormatPosition(l1)} R1={P4Guide_FormatPosition(r1)}");
        for (var i = 0; i < 8; i++)
        {
            var objectId = i < accessory.Data.PartyList.Count ? accessory.Data.PartyList[i] : 0;
            P4Guide_DebugEcho(accessory, $"{P4Guide_PartyPriorityLabel(i)} {P4Guide_FormatObjectId(objectId)} => color={P4Guide_FormatP4Color(colors[i])} side={P4Guide_FormatP4Side(sides[i])} mark={P4Guide_FormatP4Mark(marks[i])}");
        }
    }

    private void P4Guide_DrawStaticCircle(ScriptAccessory accessory, string name, Vector3 position, float radius, int duration, Vector4? color = null, int delay = 0)
    {
        var dp = DrawTools.Create(accessory, name: name, position: position, scale: new Vector2(radius), color: color ?? accessory.Data.DefaultSafeColor, duration: duration, delay: delay, scaleMode: ScaleMode.None);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, dp);
    }

    private void P4Guide_DrawGuide(ScriptAccessory accessory, string name, Vector3 targetPosition, int duration, int delay = 0, Vector4? color = null)
    {
        var dp = DrawTools.Create(accessory, name: name, owner: P4Guide_GetMyId(accessory), targetPosition: targetPosition, scale: new Vector2(0.5f), scaleMode: ScaleMode.YByDistance, color: UnifiedGuidanceColor, delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, dp);
    }

    private void P4Guide_RecordXmlPetrifyTruth(int param, uint targetId)
    {
        // 对应 XML 的 1A:808 / NPC 目标 / 46[12]，不使用 11 秒窗口限制。
        if ((targetId & 0xF0000000) != 0x40000000 || (param != 1121 && param != 1122))
            return;
        lock (P4Guide__p4Lock)
            P4Guide__p4XmlPetrifyTrueEye = param == 1122;
    }

    private void P4Guide_RecordXmlPetrifyStatus(int partyIndex, int durationMs)
    {
        var round = Math.Round(durationMs / 1000.0) switch { 60 => 0, 69 => 1, _ => -1 };
        if (round < 0 || partyIndex < 0 || partyIndex >= 8)
            return;
        lock (P4Guide__p4Lock)
            P4Guide__p4XmlPetrifyStates[round, partyIndex] = P4Guide__p4XmlPetrifyTrueEye ? 1 : 2;
    }

    [ScriptMethod(name: "P4指路 · 石化眼XML释放阶段", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(5464|454|1382)$"], suppress: 1000, userControl: false)]
    public void P4Guide_XmlPetrifyReleasePhase(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        var generation = P4Guide__generation;
        // XML 的 P42 初始化在这些状态出现后延迟 1000ms 执行。
        ScriptRuntime.Schedule(accessory, 1000, () =>
        {
            lock (P4Guide__p4Lock)
            {
                if (generation == P4Guide__generation && P4Guide__phase == P4Guide_Phase.P4 && P4Guide__p4XmlPetrifyPhase == 41)
                    P4Guide__p4XmlPetrifyPhase = 42;
            }
        });
    }

    [ScriptMethod(name: "P4 石化眼 (XML站位与就近指路)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47775|47777|47768|47774|47781)$"])]
    public void P4Guide_XmlPetrifyStartCasting(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (P4Guide__phase != P4Guide_Phase.P4 || !P4Guide_TryGetActionId(@event, out var actionId))
            return;
        if (actionId == 47781) // BAA5：与 XML 一样进入 P43，不再响应石化眼的冰雷触发。
        {
            lock (P4Guide__p4Lock)
                P4Guide__p4XmlPetrifyPhase = 43;
            return;
        }

        var round = actionId == 47775 || actionId == 47777 ? 0 : 1;
        var northAngle = Math.PI;
        if (round == 0)
        {
            // XML 107 使用读条包中的坐标；可达鸭将其提供为 EffectPosition。
            var position = @event.Has("EffectPosition") ? @event.EffectPosition : @event.SourcePosition;
            if (!P4Guide_IsLikelyArenaPosition(position))
                position = @event.SourcePosition;
            if (!P4Guide_TryGetXmlPetrifyNorth(position, @event.SourceRotation, out northAngle))
                return;
        }

        var myIndex = P4Guide_GetMyIndex(accessory);
        if (myIndex < 0 || myIndex >= 8)
            return;
        bool face;
        int generation;
        lock (P4Guide__p4Lock)
        {
            if (P4Guide__p4XmlPetrifyPhase != 42 || P4Guide__p4XmlPetrifyDrawn[round])
                return;
            P4Guide__p4XmlPetrifyDrawn[round] = true;
            generation = P4Guide__generation;
            face = Enumerable.Range(0, 8).Any(i => P4Guide__p4XmlPetrifyStates[round, i] == 2);
        }

        P4Guide_DrawXmlPetrify(accessory, generation, round, face, northAngle);
    }

    private static bool P4Guide_TryGetXmlPetrifyNorth(Vector3 position, double rotation, out double northAngle)
    {
        var dx = 100.0 - position.X;
        var dz = 100.0 - position.Z;
        northAngle = Math.PI;
        // ProjectHeight(x,y,h,100,100) > 10：只取外侧雷，边界不加容差。
        if (Math.Abs(dx * Math.Cos(rotation) - dz * Math.Sin(rotation)) <= 10.0)
            return false;
        var x = position.X - 100.0 + 20.0 * Math.Sin(rotation);
        var z = position.Z - 100.0 + 20.0 * Math.Cos(rotation);
        var direction = (Math.Atan2(x, z) / Math.PI + 1.0) * 2.0 - 0.5;
        direction = ((direction + 0.5) % 4.0 + 4.0) % 4.0 - 0.5;
        var outerDirection = (int)Math.Round(direction);
        // DirN4 以西北/西南/东南/东北为 0/1/2/3，+2 后仍为斜向，不能按 Dir4 计算。
        northAngle = -Math.PI + ((outerDirection + 2.5) % 4.0) * Math.PI / 2.0;
        return true;
    }

    private static Vector3[] P4Guide_GetXmlPetrifyPoints(int round, bool face, double northAngle)
    {
        var eyeX = face ? 4.0 : 1.0;
        var eyeZ = face ? (round == 0 ? 1.0 : 0.0) : 8.0;
        var crowdZ = face ? 8.0 : 4.0;
        var sin = Math.Sin(northAngle);
        var cos = Math.Cos(northAngle);
        // PictoACT 的 CartesianCoord.RotateTo：平面 (x,y) 对应可达鸭的 (X,Z)。
        Vector3 Transform(double x, double z) => new((float)(100.0 - x * cos - z * sin), 0.1f, (float)(100.0 + x * sin - z * cos));
        return new[] { Transform(-eyeX, eyeZ), Transform(eyeX, eyeZ), Transform(0.0, crowdZ) };
    }

    private static float P4Guide_XmlPetrifyDistanceSquared(Vector3 player, Vector3 eye)
    {
        return (player.X - eye.X) * (player.X - eye.X) + (player.Z - eye.Z) * (player.Z - eye.Z);
    }

    private static bool P4Guide_XmlPetrifyFirstTakesLeft(int firstIndex, Vector3 first, int secondIndex, Vector3 second, Vector3 left, Vector3 right)
    {
        var firstLeft = P4Guide_XmlPetrifyDistanceSquared(first, left);
        var firstRight = P4Guide_XmlPetrifyDistanceSquared(first, right);
        var secondLeft = P4Guide_XmlPetrifyDistanceSquared(second, left);
        var secondRight = P4Guide_XmlPetrifyDistanceSquared(second, right);
        var firstPriority = firstIndex is 2 or 3 or 7; // H1、H2、D4
        var secondPriority = secondIndex is 2 or 3 or 7;
        var firstNearest = Math.Min(firstLeft, firstRight);
        var secondNearest = Math.Min(secondLeft, secondRight);
        // 一人属于优先组时由该人先选；同组则最近距离较小者先选，完全等距按队伍索引。
        var firstChooses = firstPriority != secondPriority ? firstPriority : firstNearest < secondNearest || (firstNearest == secondNearest && firstIndex < secondIndex);
        // 一次算出整对分配：先选者去较近眼位（等距选左），另一人必定去剩下的眼位。
        return firstChooses ? firstLeft <= firstRight : secondLeft > secondRight;
    }

    private bool P4Guide_TryGetXmlPetrifyTarget(ScriptAccessory accessory, int round, uint myId, Vector3 left, Vector3 right, out Vector3 target)
    {
        target = default;
        lock (P4Guide__p4Lock)
        {
            var targets = P4Guide__p4XmlPetrifyTargets[round];
            if (targets.Count != 0)
                return targets.TryGetValue(myId, out target);
            var firstIndex = -1;
            var secondIndex = -1;
            for (var i = 0; i < 8; i++)
            {
                if (P4Guide__p4XmlPetrifyStates[round, i] == 0)
                    continue;
                if (firstIndex < 0)
                    firstIndex = i;
                else if (secondIndex < 0)
                    secondIndex = i;
                else
                    return false;
            }
            var party = accessory.Data.PartyList;
            if (secondIndex < 0 || secondIndex >= party.Count)
                return false;
            var firstId = party[firstIndex];
            var secondId = party[secondIndex];
            var first = accessory.Data.Objects.SearchById(firstId);
            var second = accessory.Data.Objects.SearchById(secondId);
            if (first == null || !first.IsValid() || second == null || !second.IsValid())
                return false;
            // 开始引路时只读取一次双人位置，并在同一把锁内同时保存两人的相反目标。
            var firstPosition = first.Position;
            var secondPosition = second.Position;
            var firstTakesLeft = P4Guide_XmlPetrifyFirstTakesLeft(firstIndex, firstPosition, secondIndex, secondPosition, left, right);
            targets.Add(firstId, firstTakesLeft ? left : right);
            targets.Add(secondId, firstTakesLeft ? right : left);
            return targets.TryGetValue(myId, out target);
        }
    }

    private void P4Guide_DrawXmlPetrify(ScriptAccessory accessory, int generation, int round, bool face, double northAngle)
    {
        var points = P4Guide_GetXmlPetrifyPoints(round, face, northAngle);
        var delay = round == 0 ? 0 : 4000;
        var duration = round == 0 ? 6000 : 7800;
        var prefix = $"{P4Guide_DrawPrefix}_PetrifyXml_R{round + 1}";
        var highlight = new Vector4(0f, 1f, 0f, 0.4f);
        var other = new Vector4(0.5f, 0.5f, 0.5f, 0.25f);
        var party = accessory.Data.PartyList.ToArray();
        var markedIds = new HashSet<uint>();
        lock (P4Guide__p4Lock)
        {
            for (var i = 0; i < Math.Min(8, party.Length); i++)
                if (P4Guide__p4XmlPetrifyStates[round, i] != 0)
                    markedIds.Add(party[i]);
        }
        void DrawCircle(string suffix, Vector3 point, float radius, bool eye)
        {
            var mine = markedIds.Contains(accessory.Data.Me);
            var dp = DrawTools.Create(accessory, name: $"{prefix}_{suffix}", position: point, scale: new Vector2(radius), innerScale: new Vector2(Math.Max(0f, radius - 0.12f)), radian: 2 * float.Pi, color: mine == eye ? highlight : other, delay: delay, duration: duration, scaleMode: ScaleMode.None);
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Donut, dp, current =>
            {
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    return;
                current.Color = markedIds.Contains(accessory.Data.Me) == eye ? highlight : other;
            });
        }
        DrawCircle("Left", points[0], 1.0f, true);
        DrawCircle("Right", points[1], 1.0f, true);
        DrawCircle("Crowd", points[2], 1.5f, false);
        // 替代旧点名白线：只显示当前视角的前方90度，真假按本轮记录。
        accessory.Method.RemoveDraw("^P4_诅咒之嚎_类型指示[12]_.*");
        P4Guide_DrawPetrifyFacing(accessory, generation, face, party, markedIds, delay, duration, prefix);


        if (delay == 0)
        {
            P4Guide_DrawXmlPetrifyAssignedGuide(accessory, generation, round, party, markedIds, points[0], points[1], points[2], duration, prefix);
        }
        else
        {
            // 第二轮等到箭头真正出现的时刻再取位置；延时跟随回放倍速、暂停与回跳。
            ScriptRuntime.Schedule(accessory, delay, () => P4Guide_DrawXmlPetrifyAssignedGuide(accessory, generation, round, party, markedIds, points[0], points[1], points[2], duration, prefix));
        }
    }

    private static bool P4Guide_IsInForwardQuarter(Vector3 viewer, float rotation, Vector3 eye)
    {
        var dx = eye.X - viewer.X;
        var dz = eye.Z - viewer.Z;
        var lengthSquared = dx * dx + dz * dz;
        if (lengthSquared < 0.000001f)
            return false; // 重叠时无法判定相对方向，不当成已面对。
        var dot = dx * MathF.Sin(rotation) + dz * MathF.Cos(rotation);
        return dot >= MathF.Sqrt(lengthSquared) * MathF.Cos(MathF.PI / 4f) - 0.00001f;
    }

    private static bool P4Guide_PetrifyFacingSafe(bool fakeEye, bool marked, int visibleEyes)
        => fakeEye ? visibleEyes == (marked ? 1 : 2) : visibleEyes == 0;

    private void P4Guide_DrawPetrifyFacing(ScriptAccessory accessory, int generation, bool fakeEye,
        uint[] party, HashSet<uint> markedIds, int delay, int duration, string prefix)
    {
        // 参考龙诗P2：Default/Fan + Owner跟随角色旋转；颜色在回调按当前面向直接切换。
        var dp = DrawTools.Create(accessory, name: $"{prefix}_Facing", owner: accessory.Data.Me,
            scale: new Vector2(5f), radian: MathF.PI / 2f, rotation: 0f,
            color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration, scaleMode: ScaleMode.None);
        dp.FixRotation = false;
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Fan, dp, current =>
        {
            lock (P4Guide__p4Lock)
            {
                var viewId = accessory.Data.Me;
                var viewer = accessory.Data.Objects.SearchById(viewId);
                current.Owner = viewId;
                if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4 ||
                    !party.Contains(viewId) || viewer == null || !viewer.IsValid())
                {
                    current.Scale = Vector2.Zero;
                    return;
                }
                current.Scale = new Vector2(5f);
                var visible = 0;
                var known = markedIds.Count == 2;
                var viewerPosition = viewer.Position;
                var viewerRotation = viewer.Rotation;
                foreach (var eyeId in markedIds)
                {
                    if (eyeId == viewId)
                        continue;
                    var eye = accessory.Data.Objects.SearchById(eyeId);
                    if (eye == null || !eye.IsValid())
                    {
                        known = false;
                        continue;
                    }
                    if (P4Guide_IsInForwardQuarter(viewerPosition, viewerRotation, eye.Position))
                        visible++;
                }
                var safe = known && P4Guide_PetrifyFacingSafe(fakeEye, markedIds.Contains(viewId), visible);
                current.Color = safe ? new Vector4(0f, 1f, 0f, 0.75f) : accessory.Data.DefaultDangerColor;
            }
        });
    }

    private void P4Guide_DrawXmlPetrifyAssignedGuide(ScriptAccessory accessory, int generation, int round, uint[] party, HashSet<uint> markedIds, Vector3 left, Vector3 right, Vector3 crowd, int duration, string prefix)
    {
        lock (P4Guide__p4Lock)
        {
            if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                return;
            // 无论开始时观察点名者还是人群，都在这一刻计算并锁定整对分配。
            P4Guide_TryGetXmlPetrifyTarget(accessory, round, accessory.Data.Me, left, right, out _);
            var targets = P4Guide__p4XmlPetrifyTargets[round];
            bool TryResolve(uint viewId, out Vector3 target)
            {
                if (targets.TryGetValue(viewId, out target))
                    return true;
                target = crowd;
                return party.Contains(viewId) && !markedIds.Contains(viewId);
            }
            var myId = accessory.Data.Me;
            var ready = TryResolve(myId, out var target);
            var dp = DrawTools.Create(accessory, name: $"{prefix}_Guide", owner: myId, targetPosition: target, scale: ready ? new Vector2(0.5f) : Vector2.Zero, scaleMode: ScaleMode.YByDistance, color: UnifiedGuidanceColor, duration: duration);
            // 回调只跟随主视角查已锁定的结果，不再读取位置或计算距离。
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, dp, current =>
            {
                lock (P4Guide__p4Lock)
                {
                    if (generation != P4Guide__generation || P4Guide__phase != P4Guide_Phase.P4)
                    {
                        current.Scale = Vector2.Zero;
                        return;
                    }
                    var viewId = accessory.Data.Me;
                    current.Owner = viewId;
                    if (TryResolve(viewId, out var viewTarget))
                    {
                        current.TargetPosition = viewTarget;
                        current.Scale = new Vector2(0.5f);
                    }
                    else
                    {
                        current.Scale = Vector2.Zero;
                    }
                }
            });
        }
    }

    [ScriptMethod(name: "P4指路 · P4开始", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49884"], userControl: false)]
    public void P4Guide_P4_Start(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        P4Guide__phase = P4Guide_Phase.P4;
        P4Guide_ResetMechanic(accessory);
    }

    [ScriptMethod(name: "P4指路 · P4 2056真伪窗口", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:2056"], userControl: false)]
    public void P4Guide_P4_StatusTruthWindow(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        if (!int.TryParse(@event["Param"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var param))
            return;
        if (P4Guide_TryGetTargetId(@event, out var truthTargetId))
            P4Guide_RecordXmlPetrifyTruth(param, truthTargetId);
        if (!P4Guide_TryGetTargetDataId(@event, accessory, out var targetDataId))
            return;
        var now = P4Guide_NowMs();
        if (targetDataId == P4Guide_P4XDataId && (param == 1121 || param == 1122))
        {
            var targetPosition = P4Guide_ResolveEventTargetPosition(@event, accessory);
            var newTwelveDirection = P4Guide_DefaultNorth;
            var directionReady = P4Guide_IsLikelyArenaPosition(targetPosition) && P4Guide_TryNormalizeFromCenter(targetPosition, out newTwelveDirection);
            lock (P4Guide__p4Lock)
            {
                P4Guide__p4XParam = param;
                P4Guide__p4XUpdatedAt = now;
                P4Guide__p4XExpiresAt = now + P4Guide_P4StatusWindowMs;
                P4Guide__p4XEventCount++;
                if (P4Guide__p4XEventCount == 3)
                {
                    P4Guide__p4GroupSnapshotParam = param;
                    P4Guide__p4GroupSnapshotAt = now;
                }

                if (P4Guide__p4XEventCount == 4)
                {
                    P4Guide__p4FourthXParam = param;
                    P4Guide__p4FourthSnapshotAt = now;
                    P4Guide__p4FourthTargetPosition = targetPosition;
                    P4Guide__p4FourthNewTwelveDirection = directionReady ? newTwelveDirection : P4Guide_DefaultNorth;
                    P4Guide__p4FourthDirectionReady = directionReady;
                }
            }
        }
        else if (targetDataId == P4Guide_P4CDataId && (param == 1119 || param == 1120))
        {
            lock (P4Guide__p4Lock)
            {
                P4Guide__p4CParam = param;
                P4Guide__p4CUpdatedAt = now;
                P4Guide__p4CExpiresAt = now + P4Guide_P4StatusWindowMs;
            }
        }

        P4Guide_ScheduleP4LaterGroupsIfReady(accessory);
    }

    [ScriptMethod(name: "P4指路 · P4 状态变量赋值", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(554[1-8]|454|1382|4887|4888|5464)$"], userControl: false)]
    public void P4Guide_P4_TrackedStatusAdd(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        if (!P4Guide_TryGetStatusId(@event, out var rawStatusId))
            return;
        var directTrue = P4Guide_TryGetP4DirectTrueStatus(rawStatusId, out var directTrueStatusId);
        var statusId = directTrue ? directTrueStatusId : rawStatusId;
        if (!P4Guide_TryGetP4TrackedStatusIndex(statusId, out var statusIndex))
            return;
        if (!P4Guide_TryGetTargetId(@event, out var targetId))
            return;
        var partyIndex = accessory.GetPlayerIdIndex(targetId);
        if (partyIndex < 0 || partyIndex >= 8)
            return;
        var now = P4Guide_NowMs();
        var hasDuration = P4Guide_TryGetDurationMs(@event, out var durationMs);
        if (rawStatusId == 5543 && hasDuration)
            P4Guide_RecordXmlPetrifyStatus(partyIndex, durationMs);
        var assigned = false;
        var assignedState = P4Guide_P4StateUnknown;
        var xParam = 0;
        var cParam = 0;
        var xExpiresAt = 0L;
        var cExpiresAt = 0L;
        var xRemainingMs = 0;
        var cRemainingMs = 0;
        var xActive = false;
        var cActive = false;
        var usedWindow = "-";
        var usedParam = 0;
        var usedWindowRemainingMs = 0;
        var storedState = P4Guide_P4StateUnknown;
        var storedRemainingMs = 0;
        var chainRound = 0;
        P4Guide_P4ChainStep chainStep = P4Guide_P4ChainStep.None;
        lock (P4Guide__p4Lock)
        {
            if (hasDuration)
                P4Guide__p4StatusExpiresAtByPartyAndStatus[partyIndex, statusIndex] = now + durationMs;
            if (directTrue)
            {
                P4Guide__p4StatusStateByPartyAndStatus[partyIndex, statusIndex] = P4Guide_P4StateTrue;
                assigned = true;
                assignedState = P4Guide_P4StateTrue;
                usedWindow = "direct";
            }
            else if (P4Guide_IsP4ChainDebugStatus(statusId) && P4Guide_TryResolveP4LaterStateFromWindow(statusId, P4Guide__p4XParam, P4Guide__p4XExpiresAt, P4Guide__p4CParam, P4Guide__p4CExpiresAt, now, out var laterStateValue, out usedWindow, out usedParam, out usedWindowRemainingMs))
            {
                P4Guide__p4StatusStateByPartyAndStatus[partyIndex, statusIndex] = laterStateValue;
                assigned = true;
                assignedState = laterStateValue;
                if (hasDuration)
                {
                    P4Guide__p4BuffRecords.Add(new P4Guide_P4BuffRecord { PartyIndex = partyIndex, StatusId = statusId, State = laterStateValue, DurationMs = durationMs, ExpiresAt = now + durationMs, });
                }
            }
            else if (!P4Guide_IsP4ChainDebugStatus(statusId) && P4Guide_TryGetActiveP4StateValueLocked(now, out var stateValue, out usedWindow, out usedParam, out usedWindowRemainingMs))
            {
                P4Guide__p4StatusStateByPartyAndStatus[partyIndex, statusIndex] = stateValue;
                assigned = true;
                assignedState = stateValue;
            }

            xParam = P4Guide__p4XParam;
            cParam = P4Guide__p4CParam;
            xExpiresAt = P4Guide__p4XExpiresAt;
            cExpiresAt = P4Guide__p4CExpiresAt;
            xRemainingMs = P4Guide_RemainingMs(P4Guide__p4XExpiresAt, now);
            cRemainingMs = P4Guide_RemainingMs(P4Guide__p4CExpiresAt, now);
            xActive = P4Guide__p4XParam != 0 && xRemainingMs > 0;
            cActive = P4Guide__p4CParam != 0 && cRemainingMs > 0;
            storedState = P4Guide__p4StatusStateByPartyAndStatus[partyIndex, statusIndex];
            storedRemainingMs = P4Guide_RemainingMs(P4Guide__p4StatusExpiresAtByPartyAndStatus[partyIndex, statusIndex], now);
            chainRound = P4Guide__p4ChainRound;
            chainStep = P4Guide__p4ChainStep;
        }

        if (P4Guide_IsP4ChainDebugStatus(statusId))
        {
            P4Guide_DebugEcho(accessory, $"P4BUFF+ r={chainRound}/{chainStep} {P4Guide_PartyPriorityLabel(partyIndex)} {P4Guide_P4BuffName(statusId)} id={statusId} set={(assigned ? assignedState.ToString(CultureInfo.InvariantCulture) : "-")} now={storedState}({P4Guide_FormatRemainingMs(storedRemainingMs)}) dur={(hasDuration ? P4Guide_FormatRemainingMs(durationMs) : "-")} use={P4Guide_FormatP4UsedWindowDebug(usedWindow, usedParam, usedWindowRemainingMs)} {P4Guide_FormatP4WindowDebug("X", xParam, xRemainingMs, xActive)} {P4Guide_FormatP4WindowDebug("C", cParam, cRemainingMs, cActive)}");
            P4Guide_ScheduleP4LaterGroupsIfReady(accessory);
        }
    }

    [ScriptMethod(name: "P4指路 · P4 50070后续循环开始", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:50070"], userControl: false)]
    public void P4Guide_P4_ChainStartActionEffect(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        accessory.Method.RemoveDraw($"{P4Guide_DrawPrefix}_P4_First_.*");
        P4Guide_ClearP4CommandMarksNow(accessory);

        P4Guide_DebugEcho(accessory, "P4 later timeline start by 50070");
        P4Guide_ScheduleP4LaterGroupsIfReady(accessory);
    }

    [ScriptMethod(name: "P4指路 · P4 后续状态移除推进", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:regex:^554[3-8]$"], userControl: false)]
    public void P4Guide_P4_TrackedStatusRemove(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        if (!P4Guide_TryGetStatusId(@event, out var statusId))
            return;
        if (!P4Guide_TryGetP4TrackedStatusIndex(statusId, out var statusIndex))
            return;
        if (!P4Guide_TryGetTargetId(@event, out var targetId))
            return;
        var partyIndex = accessory.GetPlayerIdIndex(targetId);
        if (partyIndex < 0 || partyIndex >= 8)
            return;
    }

    [ScriptMethod(name: "P4指路 · P4 后续危险范围捕获", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(47777|47775|47768|47774)$"], userControl: false)]
    public void P4Guide_P4_LaterDangerStartCasting(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        if (!P4Guide_TryGetActionId(@event, out var actionId))
            return;
        P4Guide_P4DangerRecord record;
        if (actionId == 47777 || actionId == 47775)
        {
            record = new P4Guide_P4DangerRecord
            {
                ActionId = actionId,
                Shape = P4Guide_P4DangerShape.Rect,
                Position = @event.SourcePosition,
                Rotation = @event.SourceRotation,
                CapturedAt = P4Guide_NowMs(),
            };
        }
        else
        {
            record = new P4Guide_P4DangerRecord
            {
                ActionId = actionId,
                Shape = P4Guide_P4DangerShape.Fan,
                Position = P4Guide_P4ArenaCenter,
                Rotation = @event.SourceRotation,
                CapturedAt = P4Guide_NowMs(),
            };
        }

        var shouldTryFinal = false;
        lock (P4Guide__p4Lock)
        {
            P4Guide__p4DangerRecords.Add(record);
            shouldTryFinal = P4Guide__p4FGroupStartedAt > 0 && !P4Guide__p4FGroupDangerDrawn;
        }

        P4Guide_DebugEcho(accessory, $"P4DANGER+ id={actionId} shape={record.Shape} pos={P4Guide_FormatPosition(record.Position)} rot={record.Rotation:F3}");
        if (shouldTryFinal)
            P4Guide_TryDrawP4FinalSafe(accessory, P4Guide__generation);
    }

    [ScriptMethod(name: "P4指路 · P4 一运半场指路", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:regex:^(50068|50069)$"], userControl: false)]
    public void P4Guide_P4_FirstMechanicGuide(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        P4Guide__acc = accessory;
        if (P4Guide__phase != P4Guide_Phase.P4)
            return;
        if (!P4Guide_TryGetActionId(@event, out var actionId))
            return;
        var states = new int[8, 10];
        int fourthParam;
        int fourthCount;
        long fourthSnapshotAt;
        Vector3 fourthTargetPosition;
        Vector3 blueSourcePosition;
        Vector3 purpleSourcePosition;
        Vector3 newTwelveDirection;
        Vector3 midpoint;
        lock (P4Guide__p4Lock)
        {
            if (P4Guide__p4HotpotResolved)
                return;
            if (actionId == P4Guide_P4ResolveActionId)
            {
                P4Guide__p4HotpotBlueSourcePosition = @event.SourcePosition;
                P4Guide__p4HotpotBlueSourceReady = true;
            }
            else if (actionId == P4Guide_P4PurpleSourceActionId)
            {
                P4Guide__p4HotpotPurpleSourcePosition = @event.SourcePosition;
                P4Guide__p4HotpotPurpleSourceReady = true;
            }
            else
            {
                return;
            }

            fourthParam = P4Guide__p4FourthXParam;
            fourthCount = P4Guide__p4XEventCount;
            fourthSnapshotAt = P4Guide__p4FourthSnapshotAt;
            fourthTargetPosition = P4Guide__p4FourthTargetPosition;
            blueSourcePosition = P4Guide__p4HotpotBlueSourcePosition;
            purpleSourcePosition = P4Guide__p4HotpotPurpleSourcePosition;
            if (!P4Guide__p4HotpotBlueSourceReady || !P4Guide__p4HotpotPurpleSourceReady)
            {
                P4Guide_DebugEcho(accessory, $"P4HOTPOT WAIT action={actionId} blueReady={P4Guide__p4HotpotBlueSourceReady} purpleReady={P4Guide__p4HotpotPurpleSourceReady} blue50069={P4Guide_FormatPosition(P4Guide__p4HotpotBlueSourcePosition)} purple50068={P4Guide_FormatPosition(P4Guide__p4HotpotPurpleSourcePosition)}");
                return;
            }

            if (fourthParam != 1121 && fourthParam != 1122)
            {
                P4Guide_DebugEcho(accessory, $"P4一运结算跳过：第四次19510/2056未就绪 param={fourthParam} target={P4Guide_FormatPosition(P4Guide__p4FourthTargetPosition)}");
                return;
            }

            midpoint = new Vector3((blueSourcePosition.X + purpleSourcePosition.X) * 0.5f, (blueSourcePosition.Y + purpleSourcePosition.Y) * 0.5f, (blueSourcePosition.Z + purpleSourcePosition.Z) * 0.5f);
            if (!P4Guide_TryNormalizeFromCenter(midpoint, out newTwelveDirection))
            {
                P4Guide_DebugEcho(accessory, $"P4一运结算跳过：50068/50069中点无效 blue50069={P4Guide_FormatPosition(blueSourcePosition)} purple50068={P4Guide_FormatPosition(purpleSourcePosition)} mid={P4Guide_FormatPosition(midpoint)}");
                return;
            }

            Array.Copy(P4Guide__p4StatusStateByPartyAndStatus, states, P4Guide__p4StatusStateByPartyAndStatus.Length);
            P4Guide__p4HotpotResolved = true;
        }

        var rightVector = P4Guide_RightVectorFromNewTwelve(newTwelveDirection);
        var l1 = P4Guide_P4ArenaCenter - rightVector * P4Guide_P4GuideOffset;
        var r1 = P4Guide_P4ArenaCenter + rightVector * P4Guide_P4GuideOffset;
        P4Guide_P4HalfSide blueSide = P4Guide_SideOfPosition(blueSourcePosition, rightVector);
        P4Guide_P4HalfSide purpleSide = P4Guide_SideOfPosition(purpleSourcePosition, rightVector);
        var blueDelta = new Vector3(blueSourcePosition.X - P4Guide_P4ArenaCenter.X, 0.0f, blueSourcePosition.Z - P4Guide_P4ArenaCenter.Z);
        var purpleDelta = new Vector3(purpleSourcePosition.X - P4Guide_P4ArenaCenter.X, 0.0f, purpleSourcePosition.Z - P4Guide_P4ArenaCenter.Z);
        var blueDot = blueDelta.X * rightVector.X + blueDelta.Z * rightVector.Z;
        var purpleDot = purpleDelta.X * rightVector.X + purpleDelta.Z * rightVector.Z;
        P4Guide_P4HalfColor leftColor = blueSide == P4Guide_P4HalfSide.Left ? P4Guide_P4HalfColor.Blue : purpleSide == P4Guide_P4HalfSide.Left ? P4Guide_P4HalfColor.Purple : P4Guide_P4HalfColor.Unknown;
        P4Guide_P4HalfColor rightColor = blueSide == P4Guide_P4HalfSide.Right ? P4Guide_P4HalfColor.Blue : purpleSide == P4Guide_P4HalfSide.Right ? P4Guide_P4HalfColor.Purple : P4Guide_P4HalfColor.Unknown;
        if (leftColor == P4Guide_P4HalfColor.Unknown && rightColor != P4Guide_P4HalfColor.Unknown)
            leftColor = P4Guide_OppositeColor(rightColor);
        if (rightColor == P4Guide_P4HalfColor.Unknown && leftColor != P4Guide_P4HalfColor.Unknown)
            rightColor = P4Guide_OppositeColor(leftColor);
        var fourthAgeMs = fourthSnapshotAt > 0 ? P4Guide_NowMs() - fourthSnapshotAt : -1;
        P4Guide_DebugEcho(accessory, $"P4HOTPOT DIAG xCount={fourthCount} fourthParam={fourthParam} fourthAge={fourthAgeMs}ms fourthTarget={P4Guide_FormatPosition(fourthTargetPosition)} blue50069={P4Guide_FormatPosition(blueSourcePosition)} purple50068={P4Guide_FormatPosition(purpleSourcePosition)} mid={P4Guide_FormatPosition(midpoint)} new12={P4Guide_FormatPosition(newTwelveDirection)} rightVec={P4Guide_FormatPosition(rightVector)} blueDot={blueDot:F3} purpleDot={purpleDot:F3} blueSide={P4Guide_FormatP4Side(blueSide)} purpleSide={P4Guide_FormatP4Side(purpleSide)} left={P4Guide_FormatP4Color(leftColor)} right={P4Guide_FormatP4Color(rightColor)}");
        var sides = new P4Guide_P4HalfSide[8];
        var colors = new P4Guide_P4HalfColor[8];
        for (var i = 0; i < 8; i++)
        {
            if (!P4Guide_TryResolveP4PlayerColor(states, i, out P4Guide_P4HalfColor color, out _, out _))
            {
                colors[i] = P4Guide_P4HalfColor.Unknown;
                sides[i] = P4Guide_P4HalfSide.Unknown;
                continue;
            }

            colors[i] = color;
            sides[i] = P4Guide_SideForColor(color, leftColor, rightColor);
        }

        var marks = P4Guide_BuildP4CommandMarks(sides);
        lock (P4Guide__p4Lock)
        {
            Array.Copy(sides, P4Guide__p4ResolvedSideByPartyIndex, sides.Length);
            Array.Copy(colors, P4Guide__p4ResolvedColorByPartyIndex, colors.Length);
            Array.Copy(marks, P4Guide__p4CommandMarkByPartyIndex, marks.Length);
        }

        P4Guide_ApplyP4CommandMarks(accessory, marks);
        var myIndex = P4Guide_GetMyIndex(accessory);
        if (myIndex >= 0 && myIndex < sides.Length)
        {
            P4Guide_P4HalfSide mySide = sides[myIndex];
            if (mySide == P4Guide_P4HalfSide.Left || mySide == P4Guide_P4HalfSide.Right)
            {
                var targetPosition = mySide == P4Guide_P4HalfSide.Right ? r1 : l1;
                P4Guide_DrawGuide(accessory, $"{P4Guide_DrawPrefix}_P4_First_Guide", targetPosition, P4Guide_P4GuideDurationMs);
                P4Guide_DrawStaticCircle(accessory, $"{P4Guide_DrawPrefix}_P4_First_Target", targetPosition, 0.25f, P4Guide_P4GuideDurationMs, UnifiedGuidanceColor);
                P4Guide_DebugEcho(accessory, $"P4一运指路已画：my={P4Guide_PartyPriorityLabel(myIndex)} side={P4Guide_FormatP4Side(mySide)} color={P4Guide_FormatP4Color(colors[myIndex])} target={P4Guide_FormatPosition(targetPosition)} duration={P4Guide_P4GuideDurationMs}ms");

            }
            else
            {
                P4Guide_DebugEcho(accessory, $"P4一运指路未画：my={P4Guide_PartyPriorityLabel(myIndex)} side={P4Guide_FormatP4Side(mySide)} color={P4Guide_FormatP4Color(colors[myIndex])}");
            }
        }
        else
        {
            P4Guide_DebugEcho(accessory, $"P4一运指路未画：myIndex={myIndex} partyCount={accessory.Data.PartyList.Count}");
        }

        P4Guide_DebugP4Resolve(accessory, states, sides, colors, marks, fourthParam, blueSide, leftColor, rightColor, newTwelveDirection, l1, r1);
    }
#endregion P4 指路
    [ScriptMethod(name: "P5 (阶段控制)", eventType: EventTypeEnum.Targetable, eventCondition: ["DataId:19511"], userControl: false)]
    public void P5_阶段控制(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 4 && !skipPhaseChecks)
        {
            return;
        }

        if (!string.Equals(@event["Targetable"], "True"))
        {
            return;
        }

        if (!preserveDrawingsWhileSwitchingPhase)
        {
            accessory.Method.RemoveDraw(".*");
        }

        StopPreviousPhase(accessory, 5);
        majorPhase = 5;
        phase = 1;
        if (enableDebugLogging)
        {
            accessory.Log.Debug($"majorPhase={majorPhase}\nphase={phase}");
        }
    }

    [ScriptMethod(name: "P5 癫狂交响曲 神圣 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47952"])]
    public void P5_癫狂交响曲_神圣_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        for (uint i = 3; i <= 8; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
            currentProperties.CentreResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
            currentProperties.CentreOrderIndex = i;
            currentProperties.Color = accessory.Data.DefaultDangerColor;
            currentProperties.DestoryAt = 5875;
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }

        for (uint i = 1; i <= 3; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
            currentProperties.CentreResolvePattern = PositionResolvePatternEnum.PlayerNearestOrder;
            currentProperties.CentreOrderIndex = i;
            currentProperties.Color = accessory.Data.DefaultDangerColor;
            currentProperties.Delay = 5875;
            currentProperties.DestoryAt = 3125;
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }
    }

    [ScriptMethod(name: "P5 癫狂交响曲 核爆与混沌核爆 (范围)", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47952"])]
    public void P5_癫狂交响曲_核爆与混沌核爆_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["SourceId"], out var sourceId))
        {
            return;
        }

        var currentProperties = DrawTools.Create(accessory);
        for (uint i = 1; i <= 2; ++i)
        {
            currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
            currentProperties.CentreResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
            currentProperties.CentreOrderIndex = i;
            currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
            currentProperties.DestoryAt = 5875;
            DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
        }

        currentProperties = DrawTools.Create(accessory, scale: new(5), owner: sourceId);
        currentProperties.CentreResolvePattern = PositionResolvePatternEnum.OwnerEnmityOrder;
        currentProperties.CentreOrderIndex = 1;
        currentProperties.Delay = 5875;
        currentProperties.DestoryAt = 3125;
        int myIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
        if (!isLegalPartyIndex(myIndex))
        {
            currentProperties.Color = accessory.Data.DefaultDangerColor;
        }
        else
        {
            if (isTank(myIndex))
            {
                currentProperties.Color = colourOfDirectionIndicators.V4.WithW(1);
            }
            else
            {
                currentProperties.Color = colourOfExtremelyDangerousAttacks.V4.WithW(1);
            }
        }

        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P5 癫狂交响曲 顺手加个神圣 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5351"])]
    public void P5_癫狂交响曲_顺手加个神圣_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 3375;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P5_癫狂交响曲_顺手加个神圣_范围_{targetId}", scale: new(6), owner: targetId, color: colourOfDirectionIndicators.V4.WithW(1), delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P5 癫狂交响曲 顺手加个神圣 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5351"], userControl: false)]
    public void P5_癫狂交响曲_顺手加个神圣_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P5_癫狂交响曲_顺手加个神圣_范围_{targetId}");
    }

    [ScriptMethod(name: "P5 癫狂交响曲 顺手加个核爆 (范围)", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:5350"])]
    public void P5_癫狂交响曲_顺手加个核爆_范围(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        int durationMilliseconds = 0;
        try
        {
            durationMilliseconds = JsonConvert.DeserializeObject<int>(@event["DurationMilliseconds"]);
        }
        catch (Exception e)
        {
            accessory.Log.Error("DurationMilliseconds deserialization failed.");
            return;
        }

        if (durationMilliseconds <= 0 || durationMilliseconds > MAXIMUM_DURATION)
        {
            return;
        }

        int standardDuration = 3375;
        int delay = 0;
        int duration = 0;
        if (durationMilliseconds <= standardDuration)
        {
            delay = 0;
            duration = durationMilliseconds;
        }
        else
        {
            delay = durationMilliseconds - standardDuration;
            duration = standardDuration;
        }

        var currentProperties = DrawTools.Create(accessory, name: $"P5_癫狂交响曲_顺手加个核爆_范围_{targetId}", scale: new(25), owner: targetId, color: accessory.Data.DefaultDangerColor, delay: delay, duration: duration);
        DrawTools.Send(accessory, DrawModeEnum.Default, DrawTypeEnum.Circle, currentProperties);
    }

    [ScriptMethod(name: "P5 癫狂交响曲 顺手加个核爆 (范围清除)", eventType: EventTypeEnum.StatusRemove, eventCondition: ["StatusID:5350"], userControl: false)]
    public void P5_癫狂交响曲_顺手加个核爆_范围清除(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
        {
            return;
        }

        if (string.Equals(@event["SourceId"], "00000000"))
        {
            return;
        }

        if (!convertObjectIdToDecimal(@event["TargetId"], out var targetId))
        {
            return;
        }

        accessory.Method.RemoveDraw($"P5_癫狂交响曲_顺手加个核爆_范围_{targetId}");
    }

    public static bool convertObjectIdToDecimal(string? rawObjectId,out ulong result) {
            
            result=0;

            if(string.IsNullOrWhiteSpace(rawObjectId)) {
                
                return false;
                
            }

            string objectId=rawObjectId.Trim();
            
            objectId=objectId.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?objectId.Substring(2):objectId;
            
            return ulong.TryParse(objectId,System.Globalization.NumberStyles.HexNumber,null,out result);
            
        }
    public static bool convertHandleIdToDecimal(string? rawHandle, out nint result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(rawHandle))
        {
            return false;
        }

        string handleId = rawHandle.Trim();
        handleId = handleId.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? handleId.Substring(2) : handleId;
        return nint.TryParse(handleId, System.Globalization.NumberStyles.HexNumber, null, out result);
    }

    public static bool convertStringToSignedInteger(string? rawString,out int result) {
    
            result=0;

            if(string.IsNullOrWhiteSpace(rawString)) {
        
                return false;
        
            }

            string cleanString=rawString.Trim();

            return int.TryParse(cleanString,System.Globalization.NumberStyles.Integer,null,out result);
    
        }

    public static int discretizePosition(Vector3 position, Vector3 center, int numberOfDirections, bool diagonalSplit = true)
    {
        if (diagonalSplit)
        {
            return (int)((Math.Round((numberOfDirections / 2.0d) - (numberOfDirections / 2.0d) * Math.Atan2(position.X - center.X, position.Z - center.Z) / Math.PI) % numberOfDirections + numberOfDirections) % numberOfDirections);
        }
        else
        {
            return (int)((Math.Floor((numberOfDirections / 2.0d) - (numberOfDirections / 2.0d) * Math.Atan2(position.X - center.X, position.Z - center.Z) / Math.PI) % numberOfDirections + numberOfDirections) % numberOfDirections);
        }
    }

    public static Vector3 rotatePosition(Vector3 position,Vector3 center,double radian,bool preserveHeight=true) {

            Vector2 positionInVector2=new Vector2(position.X-center.X,position.Z-center.Z);
            double polarAngleAfterRotation=Math.PI-Math.Atan2(positionInVector2.X,positionInVector2.Y)+radian;
            
            return new Vector3((float)(center.X+Math.Sin(polarAngleAfterRotation)*positionInVector2.Length()),
                ((preserveHeight)?(position.Y):(center.Y)),
                (float)(center.Z-Math.Cos(polarAngleAfterRotation)*positionInVector2.Length()));
            
        }

    public static double convertDegreesToRadians(double degree) {
            
            return degree*Math.PI/180.0;
            
        }

    public static bool isLegalPartyIndex(int partyIndex) {

            return (0<=partyIndex&&partyIndex<=7);

        }

    public static bool isSupporter(int partyIndex) {

            return partyIndex switch {

                0 => true,
                1 => true,
                2 => true,
                3 => true,
                _ => false

            };

        }

    public static bool isDps(int partyIndex) {

            return partyIndex switch {

                4 => true,
                5 => true,
                6 => true,
                7 => true,
                _ => false

            };

        }

    public static bool isMelee(int partyIndex) {

            return partyIndex switch {

                0 => true,
                1 => true,
                4 => true,
                5 => true,
                _ => false

            };

        }

    public static bool isRanged(int partyIndex) {

            return partyIndex switch {

                2 => true,
                3 => true,
                6 => true,
                7 => true,
                _ => false

            };

        }

    public static bool isTank(int partyIndex) {
            
            return isSupporter(partyIndex)&&isMelee(partyIndex);
            
        }

    public static bool isHealer(int partyIndex) {
            
            return isSupporter(partyIndex)&&isRanged(partyIndex);
            
        }

    public static bool isMeleeDps(int partyIndex) {
            
            return isDps(partyIndex)&&isMelee(partyIndex);
            
        }

    public static bool isRangedDps(int partyIndex) {
            
            return isDps(partyIndex)&&isRanged(partyIndex);
            
        }

    public static unsafe void adjustVisibility(ScriptAccessory accessory, IGameObject? targetIGameObject, bool isVisible, int recoveryDelay = -1)
    {
        if (targetIGameObject == null || !targetIGameObject.IsValid())
        {
            return;
        }

        try
        {
            var targetGameObject = ((GameObject*)(targetIGameObject.Address));
            var originalVisibility = targetGameObject->RenderFlags;
            if (isVisible)
            {
                targetGameObject->RenderFlags = VisibilityFlags.None;
            }
            else
            {
                targetGameObject->RenderFlags = VisibilityFlags.Model;
            }

            if (recoveryDelay <= 0)
            {
                return;
            }

            // 模型显示恢复属于清理动作，团灭、转阶段或卸载后也必须执行。
            Task.Delay(recoveryDelay).ContinueWith(_ =>
            {
                if (targetIGameObject == null || !targetIGameObject.IsValid())
                {
                    return;
                }

                try
                {
                    var targetGameObject = ((GameObject*)(targetIGameObject.Address));
                    targetGameObject->RenderFlags = originalVisibility;
                }
                catch (Exception e)
                {
                    accessory.Log.Error(e.ToString());
                }
            });
        }
        catch (Exception e)
        {
            accessory.Log.Error(e.ToString());
        }
    }
















    private enum P4Guide_Phase
    {
        Init,
        P4,
        Done,
    }

    public enum P4Guide_P4PlanMessageMode
    {
        Off,
        Echo,
        Party,
    }

    private enum P4Guide_P4HalfSide
    {
        Unknown,
        Left,
        Right,
    }

    private enum P4Guide_P4HalfColor
    {
        Unknown,
        Blue,
        Purple,
    }

    private enum P4Guide_P4ChainStep
    {
        None,
        Move,
        Petrify,
        Element,
    }

    private enum P4Guide_P4ClockDirection
    {
        Unknown,
        Twelve,
        Three,
        Six,
        Nine,
    }

    private enum P4Guide_P4ElementCall
    {
        Unknown,
        FireSteel,
        WaterMoon,
    }

    private enum P4Guide_P4BuffGroupKind
    {
        Unknown,
        A,
        B,
        C,
        D,
        E,
        F,
    }

    private enum P4Guide_P4DangerShape
    {
        Rect,
        Fan,
    }

    private enum P4Guide_P4BuffCategory
    {
        Mixed,
        ThunderShare,
        Petrify,
        Element,
    }

    private sealed class P4Guide_P4BuffRecord
    {
        public int PartyIndex;
        public uint StatusId;
        public int State;
        public int DurationMs;
        public long ExpiresAt;
        public int SnapshotRemainingMs;
    }

    private sealed class P4Guide_P4BuffGroup
    {
        public P4Guide_P4BuffGroupKind Kind;
        public P4Guide_P4BuffCategory Category;
        public int DurationMs;
        public int SnapshotRemainingMs;
        public long ExpiresAt;
        public readonly List<P4Guide_P4BuffRecord> Records = new List<P4Guide_P4BuffRecord>();
    }

    private sealed class P4Guide_P4DangerRecord
    {
        public uint ActionId;
        public P4Guide_P4DangerShape Shape;
        public Vector3 Position;
        public float Rotation;
        public long CapturedAt;
    }

    private const uint P4Guide_InvalidObjectId = 0xE0000000;
    private const uint P4Guide_P4StartActionId = 49884;
    private const uint P4Guide_P4PurpleSourceActionId = 50068;
    private const uint P4Guide_P4ResolveActionId = 50069;
    private const uint P4Guide_P4ChainStartActionEffectId = 50070;
    private const uint P4Guide_P4TruthStatusId = 2056;
    private const uint P4Guide_P4XDataId = 19510;
    private const uint P4Guide_P4CDataId = 19507;
    private const int P4Guide_P4StatusWindowMs = 11000;
    private const int P4Guide_P4GuideDurationMs = 6000;
    private const int P4Guide_P4ChainGuideDurationMs = 8000;
    private const int P4Guide_P4ChainDelayMs = 500;
    private const int P4Guide_P4LaterMarkApplyDelayMs = 300;
    private const int P4Guide_P4StateUnknown = 0;
    private const int P4Guide_P4StateTrue = 1;
    private const int P4Guide_P4StateFalse = 2;
    private const float P4Guide_P4GuideOffset = 4.0f;
    private const float P4Guide_P4ChainGuideOffset = 8.0f;
    private const int P4Guide_P4BuffGroupToleranceMs = 1200;
    private const int P4Guide_P4MaxScheduledGroupCount = 6;
    private const float P4Guide_P4RectDangerWidth = 10.0f;
    private const float P4Guide_P4RectDangerLength = 40.0f;
    private const float P4Guide_P4FanDangerRadius = 40.0f;
    private const float P4Guide_P4FanDangerRadian = MathF.PI / 2.0f;
    private const int P4Guide_P4DFanLookbackMs = 10000;
#region P5 绘制与指路
    public enum P5Draw_FireSafeStrategy
    {
        Auto,
        None,
        Center,
        Up,
        Down,
        Left,
        Right,
        LeftUp,
        RightUp,
        LeftDown,
        RightDown
    }






































    private const string P5Draw_DrawPrefix = "Errer_YW_P5Fire";
    private const string P5Draw_FireSafePrefix = P5Draw_DrawPrefix + "_Safe";
    private const string P5Draw_TowerPrefix = "Errer_P5T";
    private static readonly Vector3 P5Draw_ArenaCenter = new(100f, 0f, 100f);
    private static readonly Vector3 P5Draw_TowerAnchorA = new(100f, 0f, 85f);
    private const DrawModeEnum P5Draw_DM = DrawModeEnum.Default;
    private const DrawModeEnum P5Draw_DMG = DrawModeEnum.Imgui;
    private const int P5Draw_TowerGuideDurationMs = 6500;
    private const float P5Draw_FireCircleRadius = 6f;
    private const float P5Draw_FireStepDistance = 7f;
    private const int P5Draw_FireStepCount = 7;
    private const int P5Draw_FireFirstExplosionDelayMs = 700;
    private const int P5Draw_FireExplosionIntervalMs = 700;
    private const int P5Draw_FireAfterExplosionKeepMs = 0;
    private const int P5Draw_FireHitBaseMs = 4069;
    private const int P5Draw_FireHitIntervalMs = 513;
    private const int P5Draw_FireWaveIntervalMs = 2500;
    private const int P5Draw_FireGuideDurationMs = 18000;
    private const int P5Draw_FireSequenceGapMs = 10000; // 超过此间隔视为新序列，允许重新初始化
    private const int P5Draw_FireInitialPointDurationMs = 10000;
    private const float P5Draw_FireSafeCenterRadius = 1.6f;
    private const float P5Draw_FireRoutePointRadius = 1.25f;
    private const float P5Draw_FireRouteOffset = 5f;
    private const float P5Draw_FireDiagonalComponentOffset = 2.5f;
    private const float P5Draw_FireRouteLineWidth = 0.8f;
    private const float P5Draw_FireGuideWidth = 1.5f;
    private const float P5Draw_SteelRadius = 10f;
    private const float P5Draw_DonutInnerRadius = 10f;
    private const float P5Draw_DonutOuterRadius = 50f;
    private const int P5Draw_SteelDonutDurationMs = 8000;
    private const int P5Draw_WaterDelayMs = 4000;
    private const int P5Draw_WaterDurationMs = 1800;
    private const float P5Draw_WaterWidth = 10f;
    private const float P5Draw_WaterLength = 60f;
    private const float P5Draw_WaterBackOffset = 30f;
    private const float P5Draw_FloodSafeDistance = 13.5f;
    private const int P5Draw_Flood2DelayMs = 0;
    private const int P5Draw_Flood2DurationMs = 3500;
    private const int P5Draw_Flood1DelayMs = 3500;
    private const int P5Draw_Flood1DurationMs = 3000;
    private const int P5Draw_FloodMidNodeDurationMs = 350;
    private const float P5Draw_CastSpreadRadius = 5f;
    private const int P5Draw_TowerNewDebuffMinRemainMs = 16000;
    private const int P5Draw_TowerNewDebuffMaxRemainMs = 20000;
    private const int P5Draw_TowerAssignPollMs = 100;
    private int P5Draw__fireCount;
    private int P5Draw__fireCandidateLeftCol;
    private int P5Draw__fireCandidateRightCol;
    private Vector3 P5Draw__fireSafeCenter = P5Draw_ArenaCenter;
    private bool P5Draw__fireGuideInitialized;
    private bool P5Draw__fireGuideReady;
    private bool P5Draw__fireInitialPointDrawn;
    private bool P5Draw__fireRouteCompleted;
    private bool P5Draw__fireFirstHalfDrawn;
    private readonly List<int> P5Draw__fireGuideCols = new();
    private readonly List<int> P5Draw__fireGuideRels = new();
    private readonly List<(Vector3 Center, double ExpiresAt)> P5Draw__fireDangerZones = new();
    // 框架每方法一线程且无序列化，47931(初始化)与47932(步进)会并发变更火状态，
    // 迟到的 47931 会 Clear 掉已记录的相位导致 n 索引错位、误选路线分支，故加锁串行化。
    private readonly object P5Draw__fireLock = new object ();
    private DateTime P5Draw__lastFireActivityTime = DateTime.MinValue;
    private enum P5Draw_TowerElement
    {
        Fire = 2015294,
        Ice = 2015295,
        Thunder = 2015296
    }

    private static readonly P5Draw_FireSafeStrategy[] P5Draw_FireAutoStrategies =
    {
        P5Draw_FireSafeStrategy.Center,
        P5Draw_FireSafeStrategy.Center,
        P5Draw_FireSafeStrategy.Left,
        P5Draw_FireSafeStrategy.Right,
        P5Draw_FireSafeStrategy.Center,
        P5Draw_FireSafeStrategy.Center,
        P5Draw_FireSafeStrategy.Up,
        P5Draw_FireSafeStrategy.Down
    };
    private static readonly MarkType[] P5Draw_TowerMarks =
    {
        MarkType.Attack1,
        MarkType.Attack2,
        MarkType.Attack3,
        MarkType.Attack4,
        MarkType.Stop1,
        MarkType.Stop2,
        MarkType.Bind1,
        MarkType.Bind2
    };
    private static readonly string[] P5Draw_TowerLabels =
    {
        "MT",
        "ST",
        "H1",
        "H2",
        "D1",
        "D2",
        "D3",
        "D4"
    };
    private readonly object P5Draw__towerLock = new();
    private readonly Dictionary<Vector3, P5Draw_TowerElement> P5Draw__towerRoundTowers = new();
    private readonly Dictionary<int, (P5Draw_TowerElement Element, DateTime ExpireAt)> P5Draw__towerDebuffs = new();
    private readonly Dictionary<int, Vector3> P5Draw__towerRawTargets = new();
    private readonly Dictionary<int, int> P5Draw__towerMarkOrder = new();
    private readonly HashSet<P5Draw_TowerElement> P5Draw__towerSeenDouble = new();
    private readonly HashSet<int> P5Draw__towerIdlePlayers = new();
    private bool P5Draw__towerCooling, P5Draw__towerIdleLocked;
    private int P5Draw__towerMechanicSeq;
    private int P5Draw__towerRound;
    // ── 洪水2穿1：每4个读条为一组，异向配对 ──
    private int P5Draw__floodCount;
    private int P5Draw__floodGroupCount;
    private readonly Vector3[] P5Draw__floodNegPos = new Vector3[2];
    private readonly float[] P5Draw__floodNegRot = new float[2];
    private int P5Draw__negCount;
    private readonly Vector3[] P5Draw__floodPosPos = new Vector3[2];
    private readonly float[] P5Draw__floodPosRot = new float[2];
    private int P5Draw__posCount;
    private readonly float[] P5Draw__floodSeqRot = new float[4];
    private int P5Draw__seqCount;
    private Vector3? P5Draw__savedFloodSafe1;
    private Vector3? P5Draw__savedFloodMid1;
    // 框架每个事件处理器独立线程(ScriptManager 每方法一线程,无序列化)，配对读条会并发进入 OnWater，
    // 必须加锁串行化洪水状态变更，避免丢失更新(_floodCount/计数器/数组竞态)。
    private readonly object P5Draw__floodLock = new object ();
    private void P5Draw_Init(ScriptAccessory accessory)
    {
        P5Draw_ResetForsakenGuide(accessory);
        lock (P5Draw__fireLock)
        {
            P5Draw__fireCount = 0;
            P5Draw__lastFireActivityTime = DateTime.MinValue;
            P5Draw_ClearFireSafeGuideState();
        }

        P5Draw__floodCount = 0;
        P5Draw__floodGroupCount = 0;
        P5Draw__negCount = 0;
        P5Draw__posCount = 0;
        P5Draw__seqCount = 0;
        P5Draw__savedFloodSafe1 = null;
        P5Draw__savedFloodMid1 = null;
        P5Draw_ResetTowerGuideState(true);
    }

    // 遗弃末世：圆心与12点由用户实测给出，角度从该12点顺时针计算。
    private static readonly Vector3 P5Draw_ForsakenCenter = new(100.02f, 0f, 99.93f);
    private static readonly Vector3 P5Draw_ForsakenTwelveOffset = new(0.05f, 0f, -9.59f);
    private const string P5Draw_ForsakenPrefix = "KDYD_P5_Forsaken";
    // 待实战确认：按用户指定暂用00A1作为P5分摊头标；确认后只修改此常量。
    private const string P5Draw_ForsakenStackIcon = "00A1";
    private readonly object P5Draw__forsakenLock = new();
    private readonly HashSet<string> P5Draw__forsakenDamageSequences = new();
    private bool P5Draw__forsakenActive, P5Draw__forsakenMoving;
    private int P5Draw__forsakenCompleted;

    private void P5Draw_ResetForsakenGuide(ScriptAccessory accessory)
    {
        lock (P5Draw__forsakenLock)
        {
            P5Draw__forsakenActive = P5Draw__forsakenMoving = false;
            P5Draw__forsakenCompleted = 0;
            P5Draw__forsakenDamageSequences.Clear();
            accessory.Method.RemoveDraw($"^{P5Draw_ForsakenPrefix}_.*");
        }
    }

    private static Vector3 P5Draw_ForsakenPoint(float clockwiseDegrees)
    {
        var a = clockwiseDegrees * MathF.PI / 180f;
        var v = P5Draw_ForsakenTwelveOffset;
        return P5Draw_ForsakenCenter + new Vector3(
            v.X * MathF.Cos(a) - v.Z * MathF.Sin(a), 0f,
            v.X * MathF.Sin(a) + v.Z * MathF.Cos(a));
    }

    [ScriptMethod(name: "P5 · 遗弃末世起跑点", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47925"], userControl: false)]
    public void P5Draw_OnForsakenStart(Event ev, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if ((majorPhase != 5 && !skipPhaseChecks) || !P5Draw_EnableForsakenGuide)
            return;
        lock (P5Draw__forsakenLock)
        {
            if (P5Draw__forsakenActive || !ScriptRuntime.IsCurrent(accessory))
                return;
            P5Draw__forsakenActive = true;
            P5Draw__forsakenMoving = false;
            P5Draw__forsakenCompleted = 0;
            P5Draw__forsakenDamageSequences.Clear();
            accessory.Method.RemoveDraw($"^{P5Draw_ForsakenPrefix}_.*");
            var dp = DrawTools.Create(accessory, name: $"{P5Draw_ForsakenPrefix}_Start", owner: accessory.Data.Me,
                targetPosition: P5Draw_ForsakenPoint(225f), scale: new Vector2(1f),
                scaleMode: ScaleMode.YByDistance, color: UnifiedGuidanceColor, duration: P5Draw_MAXIMUM_DURATION);
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, dp,
                current => current.Owner = accessory.Data.Me);
        }
    }

    [ScriptMethod(name: "P5 · 遗弃末世分摊圆弧指路", eventType: EventTypeEnum.TargetIcon, eventCondition: ["Id:" + P5Draw_ForsakenStackIcon], userControl: false)]
    public void P5Draw_OnForsakenStack(Event ev, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if ((majorPhase != 5 && !skipPhaseChecks) || !P5Draw_EnableForsakenGuide ||
            !accessory.Data.PartyList.Any(id => (ulong)id == ev.TargetId))
            return;
        lock (P5Draw__forsakenLock)
        {
            if (!P5Draw__forsakenActive || P5Draw__forsakenMoving ||
                P5Draw__forsakenCompleted >= 4 || !ScriptRuntime.IsCurrent(accessory))
                return;
            P5Draw__forsakenMoving = true;
            accessory.Method.RemoveDraw($"^{P5Draw_ForsakenPrefix}_.*");
            P5Draw_DrawForsakenArc(accessory, 225f + 90f * P5Draw__forsakenCompleted);
        }
    }

    private void P5Draw_DrawForsakenArc(ScriptAccessory accessory, float startDegrees)
    {
        var middleOffset = P5Draw_ForsakenPoint(startDegrees + 45f) - P5Draw_ForsakenCenter;
        var radius = new Vector2(P5Draw_ForsakenTwelveOffset.X, P5Draw_ForsakenTwelveOffset.Z).Length();
        // Imgui圆弧的坐标为(x+r*sin(a),z+r*cos(a))，Rotation表示弧段中线。
        var arc = DrawTools.Create(accessory, name: $"{P5Draw_ForsakenPrefix}_Arc",
            position: P5Draw_ForsakenCenter, scale: new Vector2(radius + 0.1f),
            innerScale: new Vector2(radius - 0.1f), radian: MathF.PI / 2f,
            rotation: MathF.Atan2(middleOffset.X, middleOffset.Z), scaleMode: ScaleMode.None,
            color: UnifiedGuidanceColor, duration: P5Draw_MAXIMUM_DURATION);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Donut, arc);
        // 少量沿圆周的小箭头标明顺时针，不画穿过圆内的起终点直线。
        for (var i = 1; i <= 3; i++)
        {
            var angle = startDegrees + 22.5f * i;
            var arrow = DrawTools.Create(accessory, name: $"{P5Draw_ForsakenPrefix}_Direction{i}",
                position: P5Draw_ForsakenPoint(angle - 3f), targetPosition: P5Draw_ForsakenPoint(angle + 3f),
                scale: new Vector2(0.65f), scaleMode: ScaleMode.YByDistance,
                color: UnifiedGuidanceColor, duration: P5Draw_MAXIMUM_DURATION);
            DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Arrow, arrow);
        }
        var end = DrawTools.Create(accessory, name: $"{P5Draw_ForsakenPrefix}_Destination",
            position: P5Draw_ForsakenPoint(startDegrees + 90f), scale: new Vector2(0.4f),
            innerScale: new Vector2(0.28f), radian: 2f * MathF.PI, scaleMode: ScaleMode.None,
            color: UnifiedGuidanceColor, duration: P5Draw_MAXIMUM_DURATION);
        DrawTools.Send(accessory, DrawModeEnum.Imgui, DrawTypeEnum.Donut, end);
    }

    [ScriptMethod(name: "P5 · 遗弃末世分摊结算清图", eventType: EventTypeEnum.ActionEffect, eventCondition: ["ActionId:47929"], userControl: false)]
    public void P5Draw_OnForsakenHit(Event ev, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if ((majorPhase != 5 && !skipPhaseChecks) ||
            !accessory.Data.PartyList.Any(id => (ulong)id == ev.TargetId))
            return;
        lock (P5Draw__forsakenLock)
        {
            if (!P5Draw__forsakenActive || !P5Draw__forsakenMoving || !ScriptRuntime.IsCurrent(accessory))
                return;
            // 一次分摊对多人分别发ActionEffect；Sequence相同的结算只消费一次。
            var sequence = ev["Sequence"];
            if (!string.IsNullOrEmpty(sequence) && !P5Draw__forsakenDamageSequences.Add($"{ev.SourceId}:{sequence}"))
                return;
            P5Draw__forsakenMoving = false;
            P5Draw__forsakenCompleted++;
            accessory.Method.RemoveDraw($"^{P5Draw_ForsakenPrefix}_.*");
            if (P5Draw__forsakenCompleted == 4)
                P5Draw__forsakenActive = false;
        }
    }

    [ScriptMethod(name: "P5 · 地火安全点初始化", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47931"], userControl: false)]
    public void P5Draw_OnFireSafeGuideStart(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        P5Draw_ResetForsakenGuide(accessory);
        lock (P5Draw__fireLock)
        {
            P5Draw_EnsureFireSequenceInitialized(accessory);
            P5Draw__lastFireActivityTime = DateTime.Now;
        }
    }

    [ScriptMethod(name: "P5 · 地火步进圈", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47932"], userControl: false)]
    public void P5Draw_OnFireCast(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        var pos = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        var rot = float.Parse(@event["SourceRotation"]);
        var castDurationMs = P5Draw_DurationMs(@event, 5000);
        var delayMs = Math.Max(0, castDurationMs - P5Draw_AdvanceDrawMs);
        // 火状态(计数器/相位列表/初始化标记)在框架多线程下会并发变更，整体串行化。
        lock (P5Draw__fireLock)
        {
            P5Draw_EnsureFireSequenceInitialized(accessory);
            P5Draw__fireCount++;
            var round = P5Draw__fireCount;
            P5Draw__lastFireActivityTime = DateTime.Now;
            var dangerDir = P5Draw_RotationToDirection(rot);
            for (var i = 0; i < P5Draw_FireStepCount; i++)
                P5Draw__fireDangerZones.Add((pos + dangerDir * (P5Draw_FireStepDistance * i), P5Draw_FireClockMs() + castDurationMs + P5Draw_FireFirstExplosionDelayMs + P5Draw_FireExplosionIntervalMs * i));
            if (P5Draw_EnableFireDraw)
            {
                var dir = dangerDir;
                var fireColor = P5Draw_FireDangerColor.V4;
                for (var i = 0; i < P5Draw_FireStepCount; i++)
                {
                    var explodeAtMs = castDurationMs + P5Draw_FireFirstExplosionDelayMs + P5Draw_FireExplosionIntervalMs * i;
                    var visibleDurationMs = Math.Max(1, explodeAtMs - delayMs + P5Draw_FireAfterExplosionKeepMs);
                    var circlePos = pos + dir * (P5Draw_FireStepDistance * i);
                    var dp = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_Fire{round}_Step{i}", position: circlePos, scale: new Vector2(P5Draw_FireCircleRadius), color: fireColor, delay: delayMs, duration: visibleDurationMs, scaleMode: ScaleMode.None);
                    DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Circle, dp);
                }
            }

            if (P5Draw_EnableFireSafeGuide)
                P5Draw_HandleFireSafeGuideCast(accessory, pos);
        }
    }

    // 幂等初始化：仅在检测到"新序列"时才重置火状态并重画安全点。
    // 新序列判定：尚未初始化，或距上次火事件已超过 FireSequenceGapMs。
    // 这样迟到的 47931 不会清掉同一序列中 47932 已记录的相位。
    // 调用方必须已持有 _fireLock。
    private void P5Draw_EnsureFireSequenceInitialized(ScriptAccessory accessory)
    {
        var gapMs = (DateTime.Now - P5Draw__lastFireActivityTime).TotalMilliseconds;
        var isNewSequence = !P5Draw__fireGuideInitialized || gapMs > P5Draw_FireSequenceGapMs;
        if (!isNewSequence)
            return;
        P5Draw__fireCount = 0;
        P5Draw__fireDangerZones.Clear();
        P5Draw_ClearFireSafeGuideState();
        P5Draw__fireGuideInitialized = true;
        P5Draw_RemoveFireSafeGuideDraws(accessory);
        if (!P5Draw_EnableFireSafeGuide)
            return;
        P5Draw_FireSafeStrategy strategy = P5Draw_ResolveFireSafeStrategy(accessory);
        (P5Draw__fireCandidateLeftCol, P5Draw__fireCandidateRightCol) = P5Draw_FireCandidateColumns(strategy);
        P5Draw__fireGuideReady = P5Draw__fireCandidateLeftCol != 0 && P5Draw__fireCandidateRightCol != 0;
        if (!P5Draw__fireGuideReady)
        {
            if (P5Draw_FireSafeDebug)
                accessory.Method.SendChat($"/e [地火安全] 方向={strategy}，不启用安全点引导");
            return;
        }

        P5Draw__fireSafeCenter = P5Draw_FireSafeCenter(P5Draw__fireCandidateLeftCol, P5Draw__fireCandidateRightCol);
        P5Draw_DrawFirePoint(accessory, "Center", P5Draw__fireSafeCenter, P5Draw_FireSafeCenterRadius, 0, P5Draw_FireGuideDurationMs, P5Draw_FireSafeColor.V4);
        if (P5Draw_FireSafeDebug)
            accessory.Method.SendChat($"/e [地火安全] 方向={strategy} L={P5Draw__fireCandidateLeftCol} R={P5Draw__fireCandidateRightCol} center=({P5Draw__fireSafeCenter.X:F1},{P5Draw__fireSafeCenter.Z:F1})");
    }

    private void P5Draw_ClearFireSafeGuideState()
    {
        P5Draw__fireRouteGeneration++;
        P5Draw__fireCandidateLeftCol = 0;
        P5Draw__fireCandidateRightCol = 0;
        P5Draw__fireSafeCenter = P5Draw_ArenaCenter;
        P5Draw__fireGuideInitialized = false;
        P5Draw__fireGuideReady = false;
        P5Draw__fireInitialPointDrawn = false;
        P5Draw__fireRouteCompleted = false;
        P5Draw__fireFirstHalfDrawn = false;
        P5Draw__fireDangerZones.Clear();
        P5Draw__fireGuideCols.Clear();
        P5Draw__fireGuideRels.Clear();
    }

    private void P5Draw_HandleFireSafeGuideCast(ScriptAccessory accessory, Vector3 pos)
    {
        if (!P5Draw__fireGuideReady)
            return;
        var col = P5Draw_FireInitialColumn(pos.X);
        if (col > 3)
            return;
        var isLeft = pos.X < P5Draw_ArenaCenter.X;
        var candidateCol = isLeft ? P5Draw__fireCandidateLeftCol : P5Draw__fireCandidateRightCol;
        if (candidateCol == 0)
            return;
        var rel = P5Draw_PositiveMod(col + 1 - candidateCol, 3);
        P5Draw__fireGuideCols.Add(col);
        P5Draw__fireGuideRels.Add(rel);
        var n = P5Draw__fireGuideRels.Count;
        if (P5Draw_FireSafeDebug)
            accessory.Method.SendChat($"/e [地火安全] n={n} side={(isLeft ? "左" : "右")} cols={string.Join(":", P5Draw__fireGuideCols)} rels={string.Join(":", P5Draw__fireGuideRels)}");
        if (!P5Draw__fireInitialPointDrawn && n <= 3 && rel != 0 && P5Draw__fireGuideRels.Take(n - 1).All(r => r == 0))
        {
            P5Draw_DrawFireInitialPoint(accessory, n, rel);
            P5Draw__fireInitialPointDrawn = true;
        }

        if (P5Draw__fireRouteCompleted || n < 2)
            return;
        if (n == 2)
        {
            var rel1 = P5Draw__fireGuideRels[0];
            var rel2 = P5Draw__fireGuideRels[1];
            if (rel1 != 0 && rel2 != 0)
                P5Draw_DrawFireFullRouteFrom12(accessory, rel1, rel2);
            else if (rel1 != 0 && rel2 == 0)
                P5Draw_DrawFireFirstHalfRoute(accessory, rel1);
        }
        else if (n == 3)
        {
            var rel1 = P5Draw__fireGuideRels[0];
            var rel2 = P5Draw__fireGuideRels[1];
            var rel3 = P5Draw__fireGuideRels[2];
            if (rel1 == 0 && rel2 != 0 && rel3 != 0)
                P5Draw_DrawFireFullRouteFrom23(accessory, rel2, rel3);
        }
        else if (n == 4)
        {
            var rel1 = P5Draw__fireGuideRels[0];
            var rel2 = P5Draw__fireGuideRels[1];
            var rel3 = P5Draw__fireGuideRels[2];
            var rel4 = P5Draw__fireGuideRels[3];
            if (rel1 == 0 && rel2 == 0 && rel3 != 0 && rel4 != 0)
                P5Draw_DrawFireFullRouteFrom34(accessory, rel3, rel4);
            else if (P5Draw__fireFirstHalfDrawn && rel1 != 0 && rel2 == 0 && rel4 != 0)
                P5Draw_DrawFireSecondHalfRoute(accessory, rel1, rel4);
        }
    }

    private void P5Draw_DrawFireFullRouteFrom12(ScriptAccessory accessory, int rel1, int rel2)
    {
        var clockwise = rel1 == rel2;
        var dir4 = P5Draw_FireDir4FromRelPair(rel1, rel2);
        var lateSafeCol = P5Draw__fireCandidateRightCol + (rel2 == 1 ? 1 : 0);
        var earlyDangerCol = P5Draw__fireCandidateLeftCol + (rel1 == 1 ? 0 : 1);
        P5Draw_DrawFireFullRoute(accessory, "Full12", dir4, clockwise, P5Draw_FireDelayForColumn(lateSafeCol) - P5Draw_FireWaveIntervalMs, P5Draw_FireDelayForColumn(earlyDangerCol));
    }

    private void P5Draw_DrawFireFullRouteFrom23(ScriptAccessory accessory, int rel2, int rel3)
    {
        var clockwise = rel2 != rel3;
        var dir4 = P5Draw_FireDir4FromRelPair(rel3, rel2);
        var lateSafeCol = P5Draw__fireCandidateLeftCol + (rel3 == 1 ? 1 : 0);
        var earlyDangerCol = P5Draw__fireCandidateRightCol + (rel2 == 1 ? 0 : 1);
        P5Draw_DrawFireFullRoute(accessory, "Full23", dir4, clockwise, P5Draw_FireDelayForColumn(lateSafeCol) - P5Draw_FireWaveIntervalMs, P5Draw_FireDelayForColumn(earlyDangerCol));
    }

    private void P5Draw_DrawFireFullRouteFrom34(ScriptAccessory accessory, int rel3, int rel4)
    {
        var clockwise = rel3 == rel4;
        var dir4 = P5Draw_FireDir4FromRelPair(rel3, rel4);
        var lateSafeCol = P5Draw__fireCandidateRightCol + (rel4 == 1 ? 1 : 0);
        var earlyDangerCol = P5Draw__fireCandidateLeftCol + (rel3 == 1 ? 0 : 1);
        P5Draw_DrawFireFullRoute(accessory, "Full34", dir4, clockwise, P5Draw_FireDelayForColumn(lateSafeCol) - P5Draw_FireWaveIntervalMs, P5Draw_FireDelayForColumn(earlyDangerCol));
    }

    private void P5Draw_DrawFireFirstHalfRoute(ScriptAccessory accessory, int rel1)
    {
        var from = P5Draw_FireDiagonalPoint(rel1 == 1 ? 3 : 1);
        var to = P5Draw__fireSafeCenter + (P5Draw__fireSafeCenter - from);
        var delay = Math.Max(0, P5Draw_FireDelayForColumn(P5Draw__fireCandidateRightCol + 1) - P5Draw_FireWaveIntervalMs);
        P5Draw_StartFireRoute(accessory, "FirstHalf", new[] { from, to }, new[] { 0, delay });
        P5Draw__fireFirstHalfDrawn = true;
    }

    private void P5Draw_DrawFireSecondHalfRoute(ScriptAccessory accessory, int rel1, int rel4)
    {
        var route = P5Draw_FireFullRouteCardinals(P5Draw_FireDir4FromRelPair(rel1, rel4), rel1 == rel4);
        var delay = Math.Max(0, P5Draw_FireDelayForColumn(P5Draw__fireCandidateLeftCol + (rel1 == 1 ? 0 : 1)));
        P5Draw_StartFireRoute(accessory, "SecondHalf",
            new[] { P5Draw_FireCardinalPoint(route[1]), P5Draw_FireCardinalPoint(route[2]) }, new[] { 0, delay });
        P5Draw__fireRouteCompleted = true;
    }

    private void P5Draw_DrawFireInitialPoint(ScriptAccessory accessory, int n, int rel)
    {
        var dirN4 = n == 2 ? (rel == 1 ? 2 : 0) : (rel == 1 ? 3 : 1);
        var pos = P5Draw_FireDiagonalPoint(dirN4);
        P5Draw_DrawFirePoint(accessory, "InitialPoint", pos, P5Draw_FireRoutePointRadius, 0, P5Draw_FireInitialPointDurationMs, P5Draw_FireRouteColor.V4);
        P5Draw_DrawFireGuideTo(accessory, "InitialGuide", pos, 0, P5Draw_FireInitialPointDurationMs, P5Draw_FireRouteColor.V4);
        if (P5Draw_FireSafeDebug)
            accessory.Method.SendChat($"/e [地火安全] 初始斜点 n={n} rel={rel} dirN4={dirN4}");
    }

    private void P5Draw_DrawFireFullRoute(ScriptAccessory accessory, string suffix, int dir4, bool clockwise, int delay1, int delay2)
    {
        var route = P5Draw_FireFullRouteCardinals(dir4, clockwise);
        P5Draw_StartFireRoute(accessory, suffix,
            route.Select(P5Draw_FireCardinalPoint).ToArray(), new[] { 0, Math.Max(0, delay1), Math.Max(delay1 + 1, delay2) });
        P5Draw__fireRouteCompleted = true;
    }

    private int P5Draw__fireRouteGeneration;

    private void P5Draw_StartFireRoute(ScriptAccessory accessory, string suffix, Vector3[] points, int[] earliestMs)
    {
        P5Draw_RemoveFireRouteDraws(accessory);
        var generation = P5Draw__fireRouteGeneration;
        var prefix = $"{suffix}_Route";
        var startedAt = P5Draw_FireClockMs();
        var enteredAt = startedAt;
        var stage = 0;
        // 未来点和路线从开始就可见。危险检测只约束当前箭头切换，绝不隐藏未来圈。
        for (var i = 0; i < points.Length; i++)
            P5Draw_DrawFirePoint(accessory, $"{prefix}_P{i}", points[i], P5Draw_FireRoutePointRadius,
                0, P5Draw_MAXIMUM_DURATION, i == points.Length - 1 ? P5Draw_FireSafeColor.V4 : P5Draw_FireRouteColor.V4);
        for (var i = 1; i < points.Length; i++)
            P5Draw_DrawFireRouteLine(accessory, $"{prefix}_Line{i}", points[i - 1], points[i],
                0, P5Draw_MAXIMUM_DURATION, i == 2 ? P5Draw_FireSafeColor.V4 : P5Draw_FireRouteColor.V4);

        string Name(string item) => $"^{System.Text.RegularExpressions.Regex.Escape(P5Draw_FireSafePrefix + "_" + prefix + "_" + item)}$";
        void DrawCurrent()
        {
            accessory.Method.RemoveDraw(Name("Current"));
            P5Draw_DrawFireGuideTo(accessory, $"{prefix}_Current", points[stage], 0, P5Draw_MAXIMUM_DURATION, UnifiedGuidanceColor);
        }
        DrawCurrent(); // 第一段不受危险区限制。
        void Tick()
        {
            lock (P5Draw__fireLock)
            {
                if (generation != P5Draw__fireRouteGeneration || !ScriptRuntime.IsCurrent(accessory))
                    return;
                var now = P5Draw_FireClockMs();
                if (stage == points.Length - 1)
                {
                    if (now - enteredAt >= 5000)
                    {
                        P5Draw_RemoveFireRouteDraws(accessory);
                        return;
                    }
                }
                else
                {
                    // 每段从实际开始计时：危险等待不会耗掉下一段寿命或一次跳过两个目标。
                    var minTravelMs = stage == 0 ? 0 : Vector3.Distance(points[stage - 1], points[stage]) / 6f * 1000f + 250f;
                    if (now - startedAt >= earliestMs[stage + 1] && now - enteredAt >= minTravelMs &&
                        !P5Draw_FireCenterCovered(points[stage + 1]))
                    {
                        accessory.Method.RemoveDraw(Name($"P{stage}"));
                        if (stage > 0)
                            accessory.Method.RemoveDraw(Name($"Line{stage}"));
                        stage++;
                        enteredAt = now;
                        DrawCurrent();
                    }
                }
                ScriptRuntime.Schedule(accessory, 50, Tick);
            }
        }
        ScriptRuntime.Schedule(accessory, 50, Tick);
    }

    private void P5Draw_DrawFirePoint(ScriptAccessory accessory, string suffix, Vector3 pos, float radius, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0) return;
        var dp = DrawTools.Create(accessory, name: $"{P5Draw_FireSafePrefix}_{suffix}", position: pos, scale: new Vector2(radius), color: color, delay: delayMs, duration: durationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Circle, dp);
    }

    private void P5Draw_DrawFireGuideTo(ScriptAccessory accessory, string suffix, Vector3 target, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0) return;
        var dp = DrawTools.Create(accessory, name: $"{P5Draw_FireSafePrefix}_{suffix}", owner: accessory.Data.Me, targetPosition: target, scale: new Vector2(P5Draw_FireGuideWidth), scaleMode: ScaleMode.YByDistance, color: UnifiedGuidanceColor, delay: delayMs, duration: durationMs);
        DrawTools.Send(accessory, P5Draw_DMG, DrawTypeEnum.Displacement, dp);
    }

    private void P5Draw_DrawFireRouteLine(ScriptAccessory accessory, string suffix, Vector3 from, Vector3 to, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0) return;
        var dp = DrawTools.Create(accessory, name: $"{P5Draw_FireSafePrefix}_{suffix}", position: from, targetPosition: to, scale: new Vector2(P5Draw_FireRouteLineWidth), scaleMode: ScaleMode.YByDistance, color: color, delay: delayMs, duration: durationMs);
        DrawTools.Send(accessory, P5Draw_DMG, DrawTypeEnum.Arrow, dp, preserveColor: true);
    }

    private void P5Draw_RemoveFireSafeGuideDraws(ScriptAccessory accessory)
    {
        lock (P5Draw__fireLock)
        {
            P5Draw__fireRouteGeneration++;
            accessory.Method.RemoveDraw($"{P5Draw_FireSafePrefix}_.*");
        }
    }

    private void P5Draw_RemoveFireInitialPointDraws(ScriptAccessory accessory)
    {
        accessory.Method.RemoveDraw($"{P5Draw_FireSafePrefix}_Initial.*");
    }

    private void P5Draw_RemoveFireRouteDraws(ScriptAccessory accessory)
    {
        lock (P5Draw__fireLock)
        {
            P5Draw__fireRouteGeneration++;
            // 替换整套方案时清旧路线，保留安全中心；逐段推进只清当前方案已走过的点/线。
            accessory.Method.RemoveDraw($"^{System.Text.RegularExpressions.Regex.Escape(P5Draw_FireSafePrefix)}_(?!Center$).*");
        }
    }

    // 第三/第四圈只检查目标中心是否被半径6m的未结束地火覆盖，不检查路径、角色位置或额外半径。
    // 与插件绘图使用同一回放时钟，暂停/变速时不会使用现实时间提前判定安全。
    private static readonly Func<double> P5Draw_FireClockMs = (Func<double>)typeof(ScriptAccessory).Assembly
        .GetType("KodakkuAssist.Module.Script.Timeline.ReplayClock", true)
        .GetProperty("NowMs", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .GetGetMethod(true).CreateDelegate(typeof(Func<double>));

    private bool P5Draw_FireCenterCovered(Vector3 target)
    {
        lock (P5Draw__fireLock)
        {
            var now = P5Draw_FireClockMs();
            var radiusSquared = P5Draw_FireCircleRadius * P5Draw_FireCircleRadius;
            return P5Draw__fireDangerZones.Any(zone =>
                zone.ExpiresAt > now &&
                (zone.Center.X - target.X) * (zone.Center.X - target.X) +
                (zone.Center.Z - target.Z) * (zone.Center.Z - target.Z) <= radiusSquared);
        }
    }

    private P5Draw_FireSafeStrategy P5Draw_ResolveFireSafeStrategy(ScriptAccessory accessory)
    {
        if (P5Draw_FireSafeDirection != P5Draw_FireSafeStrategy.Auto)
            return P5Draw_FireSafeDirection;
        var partyIndex = accessory.Data.PartyList.IndexOf(accessory.Data.Me);
        return partyIndex >= 0 && partyIndex < P5Draw_FireAutoStrategies.Length ? P5Draw_FireAutoStrategies[partyIndex] : P5Draw_FireSafeStrategy.Center;
    }

    private static (int Left, int Right) P5Draw_FireCandidateColumns(P5Draw_FireSafeStrategy strategy)
    {
        return strategy switch
        {
            P5Draw_FireSafeStrategy.Center => (3, 3),
            P5Draw_FireSafeStrategy.Up => (4, 2),
            P5Draw_FireSafeStrategy.Down => (2, 4),
            P5Draw_FireSafeStrategy.Left => (2, 2),
            P5Draw_FireSafeStrategy.Right => (4, 4),
            P5Draw_FireSafeStrategy.LeftUp => (3, 1),
            P5Draw_FireSafeStrategy.RightUp => (5, 3),
            P5Draw_FireSafeStrategy.LeftDown => (1, 3),
            P5Draw_FireSafeStrategy.RightDown => (3, 5),
            _ => (0, 0)};
    }

    private static Vector3 P5Draw_FireSafeCenter(int leftCol, int rightCol)
    {
        return new Vector3(70f + 5f * leftCol + 5f * rightCol, 0f, 100f - 5f * leftCol + 5f * rightCol);
    }

    private static int P5Draw_FireInitialColumn(float x)
    {
        return P5Draw_PositiveMod((int)MathF.Round((x - 70f) / 5f), 7) + 1;
    }

    private static int P5Draw_FireDelayForColumn(int col)
    {
        return P5Draw_FireHitBaseMs + P5Draw_FireHitIntervalMs * col;
    }

    private static int P5Draw_FireDir4FromRelPair(int firstRel, int secondRel)
    {
        return (firstRel, secondRel) switch
        {
            (1, 1) => 3,
            (1, 2) => 0,
            (2, 1) => 2,
            (2, 2) => 1,
            _ => 0
        };
    }

    private static int[] P5Draw_FireFullRouteCardinals(int dir4, bool clockwise)
    {
        return (dir4, clockwise) switch
        {
            (0, false) => new[]
            {
                0,
                1,
                2
            },
            (0, true) => new[]
            {
                0,
                3,
                2
            },
            (1, false) => new[]
            {
                1,
                2,
                3
            },
            (1, true) => new[]
            {
                1,
                0,
                3
            },
            (2, false) => new[]
            {
                2,
                3,
                0
            },
            (2, true) => new[]
            {
                2,
                1,
                0
            },
            (3, false) => new[]
            {
                3,
                0,
                1
            },
            (3, true) => new[]
            {
                3,
                2,
                1
            },
            _ => new[]
            {
                0,
                1,
                2
            }
        };
    }

    private Vector3 P5Draw_FireCardinalPoint(int cardinal)
    {
        return P5Draw__fireSafeCenter + P5Draw_FireCardinalOffset(cardinal);
    }

    private static Vector3 P5Draw_FireCardinalOffset(int cardinal)
    {
        return cardinal switch
        {
            0 => new Vector3(0f, 0f, -P5Draw_FireRouteOffset),
            1 => new Vector3(-P5Draw_FireRouteOffset, 0f, 0f),
            2 => new Vector3(0f, 0f, P5Draw_FireRouteOffset),
            3 => new Vector3(P5Draw_FireRouteOffset, 0f, 0f),
            _ => Vector3.Zero
        };
    }

    private Vector3 P5Draw_FireDiagonalPoint(int dirN4)
    {
        var offset = dirN4 switch
        {
            0 => new Vector3(-P5Draw_FireDiagonalComponentOffset, 0f, -P5Draw_FireDiagonalComponentOffset),
            1 => new Vector3(-P5Draw_FireDiagonalComponentOffset, 0f, P5Draw_FireDiagonalComponentOffset),
            2 => new Vector3(P5Draw_FireDiagonalComponentOffset, 0f, P5Draw_FireDiagonalComponentOffset),
            3 => new Vector3(P5Draw_FireDiagonalComponentOffset, 0f, -P5Draw_FireDiagonalComponentOffset),
            _ => Vector3.Zero
        };
        return P5Draw__fireSafeCenter + offset;
    }

    [ScriptMethod(name: "P5 · 钢铁（地震）", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49742"], userControl: false)]
    public void P5Draw_OnSteel(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableSteelDonut)
            return;
        if (!EventExtensions.TryParseObjectId(@event["SourceId"], out var sid))
            return;
        var dp = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_Steel", owner: sid, scale: new Vector2(P5Draw_SteelRadius), color: P5Draw_SteelColor.V4, duration: P5Draw_SteelDonutDurationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Circle, dp);
    }

    [ScriptMethod(name: "P5 · 月环（龙卷）安全+危险", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49743"], userControl: false)]
    public void P5Draw_OnDonut(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableSteelDonut)
            return;
        if (!EventExtensions.TryParseObjectId(@event["SourceId"], out var sid))
            return;
        // 内圈安全区（绿色空心）
        var dpSafe = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_DonutSafe", owner: sid, scale: new Vector2(P5Draw_DonutInnerRadius), color: P5Draw_DonutSafeColor.V4, duration: P5Draw_SteelDonutDurationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Circle, dpSafe);
        // 外圈危险区（红色月环）
        var dpDanger = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_DonutDanger", owner: sid, scale: new Vector2(P5Draw_DonutOuterRadius), innerScale: new Vector2(P5Draw_DonutInnerRadius), radian: MathF.PI * 2f, color: P5Draw_DonutDangerColor.V4, duration: P5Draw_SteelDonutDurationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Donut, dpDanger);
    }

    [ScriptMethod(name: "P5 · 咏唱中分散圈", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47934"], userControl: false)]
    public void P5Draw_OnCastSpread(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        P5Draw_RemoveFireSafeGuideDraws(accessory);
        if (!P5Draw_EnableCastSpread)
            return;
        var durationMs = P5Draw_DurationMs(@event, 4700) + 1000;
        for (var i = 0; i < Math.Min(8, accessory.Data.PartyList.Count); i++)
        {
            var dp = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_CastSpread{i}", owner: accessory.Data.PartyList[i], scale: new Vector2(P5Draw_CastSpreadRadius), color: P5Draw_CastSpreadColor.V4, duration: durationMs, scaleMode: ScaleMode.None);
            DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Circle, dp);
        }
    }

    [ScriptMethod(name: "P5 · 三星踩塔机制开始", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:47938"], userControl: false)]
    public void P5Draw_OnTowerMechanicStart(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableTowerGuide)
            return;
        int seq;
        lock (P5Draw__towerLock)
        {
            P5Draw_ClearTowerGuideState(false);
            P5Draw__towerCooling = false;
            P5Draw__towerIdleLocked = false;
            seq = ++P5Draw__towerMechanicSeq;
            P5Draw__towerRound = 0;
        }

        accessory.Method.RemoveDraw($"{P5Draw_TowerPrefix}_.*");
        var delay = P5Draw_DurationMs(@event, 4700) + 1000;
        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] 机制开始，{delay}ms 后锁定闲人");
        _ = ScriptRuntime.Run(accessory, async () =>
        {
            await ScriptRuntime.Delay(accessory, delay);
            P5Draw_LockTowerIdlePlayers(accessory, seq);
        });
    }

    [ScriptMethod(name: "P5 · 三星踩塔塔收集", eventType: EventTypeEnum.ObjectEffect, eventCondition: ["Id1:16"], userControl: false)]
    public void P5Draw_OnTowerObjectEffect(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableTowerGuide)
            return;
        var pos = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        if (!EventExtensions.TryParseObjectId(@event["SourceId"], out var sourceId))
            return;
        var obj = accessory.Data.Objects.SearchById(sourceId);
        if (obj == null)
            return;
        var dataId = obj.DataId;
        if (dataId is not (2015294 or 2015295 or 2015296))
            return;
        bool shouldAssign;
        int count;
        lock (P5Draw__towerLock)
        {
            P5Draw__towerRoundTowers.TryAdd(P5Draw_RoundTowerPos(pos), (P5Draw_TowerElement)dataId);
            count = P5Draw__towerRoundTowers.Count;
            shouldAssign = count >= 4 && !P5Draw__towerCooling;
            if (shouldAssign)
                P5Draw__towerCooling = true;
        }

        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] {DateTime.Now:HH:mm:ss.fff} {P5Draw_TowerElementLabel((P5Draw_TowerElement)dataId)} ({pos.X:F1},{pos.Z:F1}) n={count}");
        if (shouldAssign)
            _ = ScriptRuntime.Run(accessory, async () => await P5Draw_WaitAndAssignTowerGuides(accessory));
    }

    [ScriptMethod(name: "P5 · 三星踩塔易伤", eventType: EventTypeEnum.StatusAdd, eventCondition: ["StatusID:regex:^(2902|2903|2998)$"], userControl: false)]
    public void P5Draw_OnTowerDebuff(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableTowerGuide)
            return;
        if (!EventExtensions.TryParseObjectId(@event["TargetId"], out var targetId))
            return;
        var partyIndex = accessory.Data.PartyList.IndexOf(targetId);
        if (partyIndex < 0)
            return;
        P5Draw_TowerElement element = int.Parse(@event["StatusID"]) switch
        {
            2902 => P5Draw_TowerElement.Fire,
            2903 => P5Draw_TowerElement.Ice,
            2998 => P5Draw_TowerElement.Thunder,
            _ => P5Draw_TowerElement.Fire
        };
        var expireAt = DateTime.Now.AddMilliseconds(P5Draw_DurationMs(@event, 20000));
        lock (P5Draw__towerLock)
            P5Draw__towerDebuffs[partyIndex] = (element, expireAt);
        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [易伤] {P5Draw_TowerPlayerLabel(partyIndex)} → {P5Draw_TowerElementLabel(element)} until {expireAt:HH:mm:ss.fff}");
    }

    private async Task P5Draw_WaitAndAssignTowerGuides(ScriptAccessory accessory)
    {
        var waited = 0;
        var pollMs = Math.Max(50, P5Draw_TowerAssignPollMs);
        var maxWaitMs = Math.Max(0, P5Draw_TowerAssignMaxWaitMs);
        while (waited < maxWaitMs)
        {
            if (P5Draw_CountCurrentTowerDebuffs() >= 6)
                break;
            await ScriptRuntime.Delay(accessory, pollMs);
            waited += pollMs;
        }

        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] 等待新易伤 {waited}ms count={P5Draw_CountCurrentTowerDebuffs()}/6");
        P5Draw_AssignTowerGuides(accessory);
    }

    private void P5Draw_AssignTowerGuides(ScriptAccessory accessory)
    {
        List<(Vector3 Pos, P5Draw_TowerElement Element, float Angle)> towers;
        Dictionary<int, (P5Draw_TowerElement Element, DateTime ExpireAt)> debuffs;
        int round;
        lock (P5Draw__towerLock)
        {
            towers = P5Draw__towerRoundTowers.Select(kv => (kv.Key, kv.Value, P5Draw_TowerAngle(kv.Key))).OrderBy(t => t.Item3).ToList();
            P5Draw__towerRoundTowers.Clear();
            debuffs = P5Draw__towerDebuffs.ToDictionary(kv => kv.Key, kv => kv.Value);
            round = ++P5Draw__towerRound;
            P5Draw__towerRawTargets.Clear();
            P5Draw__towerMarkOrder.Clear();
            P5Draw__towerCooling = false;
        }

        if (towers.Count != 4)
        {
            if (P5Draw_TowerDebug)
                accessory.Method.SendChat($"/e [塔] 第{round}轮塔数异常 {towers.Count}，跳过");
            return;
        }

        var groups = towers.GroupBy(t => t.Element).ToDictionary(g => g.Key, g => g.ToList());
        if (groups.Count != 3 || groups.Values.Count(g => g.Count == 2) != 1)
        {
            if (P5Draw_TowerDebug)
                accessory.Method.SendChat($"/e [塔] 第{round}轮元素分布异常 {string.Join(" ", groups.Select(g => $"{P5Draw_TowerElementLabel(g.Key)}x{g.Value.Count}"))}");
            return;
        }

        P5Draw_TowerElement doubleElement = groups.First(g => g.Value.Count == 2).Key;
        if (!P5Draw__towerSeenDouble.Add(doubleElement) && P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] 双塔元素重复：{P5Draw_TowerElementLabel(doubleElement)}");
        if (P5Draw_TowerDebug)
        {
            accessory.Method.SendChat($"/e ═══ 第{round}轮 塔{towers.Count} 双{P5Draw_TowerElementLabel(doubleElement)} ═══");
            foreach (var t in towers)
                accessory.Method.SendChat($"/e   {P5Draw_TowerElementLabel(t.Element)}塔 @({t.Pos.X:F1},{t.Pos.Z:F1}) ang={t.Angle:F2}");
        }

        var used = new HashSet<int>();
        var markIndex = 0;
        void Put(int partyIndex, Vector3 pos, string label)
        {
            if (markIndex >= P5Draw_TowerMarks.Length || partyIndex < 0 || partyIndex >= accessory.Data.PartyList.Count || !used.Add(partyIndex))
                return;
            lock (P5Draw__towerLock)
            {
                P5Draw__towerRawTargets[partyIndex] = pos;
                P5Draw__towerMarkOrder[partyIndex] = markIndex;
            }

            P5Draw_DrawTowerGuide(accessory, partyIndex, pos);
            if (P5Draw_TowerDebug)
                accessory.Method.SendChat($"/e   分配 {P5Draw_TowerPlayerLabel(partyIndex)} debuff:{(debuffs.TryGetValue(partyIndex, out var d) ? P5Draw_TowerElementLabel(d.Element) : "无")} → {label}");
            markIndex++;
        }

        var idlePlayers = P5Draw_GetTowerIdlePlayers();
        var now = DateTime.Now;
        var activeDebuffs = debuffs.Where(kv => !idlePlayers.Contains(kv.Key)).Where(kv =>
        {
            var remainMs = (kv.Value.ExpireAt - now).TotalMilliseconds;
            return remainMs >= P5Draw_TowerNewDebuffMinRemainMs && remainMs <= P5Draw_TowerNewDebuffMaxRemainMs;
        }).OrderBy(kv => kv.Key).ToList();
        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] 第{round}轮使用新易伤 {activeDebuffs.Count}/6 remain={P5Draw_TowerNewDebuffMinRemainMs}-{P5Draw_TowerNewDebuffMaxRemainMs}ms");
        foreach (var kv in activeDebuffs)
        {
            var target = P5Draw_ClockwiseFirstDifferentTower(towers, kv.Value.Element);
            if (target.HasValue)
                Put(kv.Key, target.Value.Pos, $"顺异:{P5Draw_TowerElementLabel(target.Value.Element)}");
        }

        var idleTarget = P5Draw_CounterClockwiseFromTowerAnchor(towers, doubleElement);
        foreach (var partyIndex in idlePlayers)
        {
            if (markIndex >= P5Draw_TowerMarks.Length)
                break;
            if (!used.Contains(partyIndex))
                Put(partyIndex, idleTarget.Pos, $"逆双:{P5Draw_TowerElementLabel(doubleElement)}");
        }

        if (P5Draw_TowerDebug)
            P5Draw_TowerSummary(accessory, towers);
    }

    private int P5Draw_CountCurrentTowerDebuffs()
    {
        var idlePlayers = P5Draw_GetTowerIdlePlayers();
        var now = DateTime.Now;
        lock (P5Draw__towerLock)
        {
            return P5Draw__towerDebuffs.Where(kv => !idlePlayers.Contains(kv.Key)).Count(kv =>
            {
                var remainMs = (kv.Value.ExpireAt - now).TotalMilliseconds;
                return remainMs >= P5Draw_TowerNewDebuffMinRemainMs && remainMs <= P5Draw_TowerNewDebuffMaxRemainMs;
            });
        }
    }

    private void P5Draw_DrawTowerGuide(ScriptAccessory accessory, int partyIndex, Vector3 pos)
    {
        if (partyIndex >= accessory.Data.PartyList.Count)
            return;
        var owner = accessory.Data.PartyList[partyIndex];
        if (P5Draw_TowerGuideSelfOnly && owner != accessory.Data.Me)
            return;
        int markIndex;
        lock (P5Draw__towerLock)
            markIndex = P5Draw__towerMarkOrder.GetValueOrDefault(partyIndex, 0);
        if (P5Draw_TowerEnableMark)
            accessory.Method.Mark(owner, P5Draw_TowerMarks[Math.Clamp(markIndex, 0, P5Draw_TowerMarks.Length - 1)]);
        var dp = DrawTools.Create(accessory, name: $"{P5Draw_TowerPrefix}_g{partyIndex}", owner: owner, targetPosition: pos, scale: new Vector2(1.5f), scaleMode: ScaleMode.YByDistance, color: UnifiedGuidanceColor, duration: P5Draw_TowerGuideDurationMs);
        DrawTools.Send(accessory, P5Draw_DMG, DrawTypeEnum.Displacement, dp);
    }

    private void P5Draw_LockTowerIdlePlayers(ScriptAccessory accessory, int seq)
    {
        List<int> idle;
        int debuffCount;
        lock (P5Draw__towerLock)
        {
            if (seq != P5Draw__towerMechanicSeq || P5Draw__towerIdleLocked)
                return;
            var now = DateTime.Now.AddMilliseconds(3000);
            var active = P5Draw__towerDebuffs.Where(kv => kv.Value.ExpireAt > now).Select(kv => kv.Key).ToHashSet();
            idle = Enumerable.Range(0, Math.Min(8, accessory.Data.PartyList.Count)).Where(i => !active.Contains(i)).OrderBy(i => i).ToList();
            debuffCount = active.Count;
            P5Draw__towerIdlePlayers.Clear();
            foreach (var i in idle)
                P5Draw__towerIdlePlayers.Add(i);
            P5Draw__towerIdleLocked = true;
        }

        if (P5Draw_TowerDebug)
            accessory.Method.SendChat($"/e [塔] 锁定闲人：{string.Join(" ", idle.Select(P5Draw_TowerPlayerLabel))} debuffs={debuffCount} idle={idle.Count}");
    }

    private List<int> P5Draw_GetTowerIdlePlayers()
    {
        lock (P5Draw__towerLock)
        {
            return P5Draw__towerIdlePlayers.OrderBy(i => i).ToList();
        }
    }

    private void P5Draw_ResetTowerGuideState(bool advanceSeq)
    {
        lock (P5Draw__towerLock)
        {
            P5Draw_ClearTowerGuideState(advanceSeq);
            P5Draw__towerCooling = false;
            P5Draw__towerIdleLocked = false;
            P5Draw__towerRound = 0;
        }
    }

    private void P5Draw_ClearTowerGuideState(bool advanceSeq)
    {
        P5Draw__towerRoundTowers.Clear();
        P5Draw__towerDebuffs.Clear();
        P5Draw__towerRawTargets.Clear();
        P5Draw__towerMarkOrder.Clear();
        P5Draw__towerSeenDouble.Clear();
        P5Draw__towerIdlePlayers.Clear();
        if (advanceSeq)
            P5Draw__towerMechanicSeq++;
    }

    private void P5Draw_TowerSummary(ScriptAccessory accessory, List<(Vector3 Pos, P5Draw_TowerElement Element, float Angle)> towers)
    {
        Dictionary<int, Vector3> raw;
        lock (P5Draw__towerLock)
            raw = new Dictionary<int, Vector3>(P5Draw__towerRawTargets);
        accessory.Method.SendChat("/e ── 踩塔汇总 ──");
        foreach (var t in towers)
        {
            var who = string.Join(" ", Enumerable.Range(0, 8).Where(i => raw.ContainsKey(i) && P5Draw_RoundTowerPos(raw[i]) == P5Draw_RoundTowerPos(t.Pos)).Select(P5Draw_TowerPlayerLabel));
            accessory.Method.SendChat($"/e   {P5Draw_TowerElementLabel(t.Element)}塔 @({t.Pos.X:F1},{t.Pos.Z:F1}) → {who}");
        }
    }

    private static (Vector3 Pos, P5Draw_TowerElement Element, float Angle)? P5Draw_ClockwiseFirstDifferentTower(List<(Vector3 Pos, P5Draw_TowerElement Element, float Angle)> towers, P5Draw_TowerElement element)
    {
        var anchors = towers.Where(t => t.Element == element).OrderBy(t => t.Angle).ToList();
        if (anchors.Count == 2 && P5Draw_ClockwiseTowerDelta(anchors[1].Angle, anchors[0].Angle) < P5Draw_ClockwiseTowerDelta(anchors[0].Angle, anchors[1].Angle))
            anchors.Reverse();
        foreach (var anchor in anchors)
        {
            var target = towers.Where(t => t.Element != element).OrderBy(t => P5Draw_ClockwiseTowerDelta(anchor.Angle, t.Angle)).FirstOrDefault();
            if (target != default)
                return target;
        }

        return null;
    }

    private static (Vector3 Pos, P5Draw_TowerElement Element, float Angle) P5Draw_CounterClockwiseFromTowerAnchor(List<(Vector3 Pos, P5Draw_TowerElement Element, float Angle)> towers, P5Draw_TowerElement element)
    {
        var anchorAngle = P5Draw_TowerAngle(P5Draw_TowerAnchorA);
        return towers.Where(t => t.Element == element).OrderBy(t => P5Draw_CounterClockwiseTowerDelta(anchorAngle, t.Angle)).First();
    }

    private static float P5Draw_ClockwiseTowerDelta(float from, float to) => (to - from + MathF.PI * 2f) % (MathF.PI * 2f);
    private static float P5Draw_CounterClockwiseTowerDelta(float from, float to) => (from - to + MathF.PI * 2f) % (MathF.PI * 2f);
    private static Vector3 P5Draw_RoundTowerPos(Vector3 pos) => new(MathF.Round(pos.X, 1), 0f, MathF.Round(pos.Z, 1));
    private static float P5Draw_TowerAngle(Vector3 pos)
    {
        var angle = MathF.Atan2(pos.X - P5Draw_ArenaCenter.X, P5Draw_ArenaCenter.Z - pos.Z);
        return angle < 0f ? angle + MathF.PI * 2f : angle;
    }

    private static string P5Draw_TowerElementLabel(P5Draw_TowerElement element) => element switch
    {
        P5Draw_TowerElement.Fire => "火",
        P5Draw_TowerElement.Ice => "冰",
        P5Draw_TowerElement.Thunder => "雷",
        _ => "?"
    };
    private static string P5Draw_TowerPlayerLabel(int index) => index >= 0 && index < P5Draw_TowerLabels.Length ? P5Draw_TowerLabels[index] : $"P{index}";
    [ScriptMethod(name: "P5 · 地水", eventType: EventTypeEnum.StartCasting, eventCondition: ["ActionId:49539"], userControl: false)]
    public void P5Draw_OnWater(Event @event, ScriptAccessory accessory)
    {
        using var eventScope = ScriptRuntime.Enter(accessory);
        if (majorPhase != 5 && !skipPhaseChecks)
            return;
        if (!P5Draw_EnableWater)
            return;
        var pos = JsonConvert.DeserializeObject<Vector3>(@event["SourcePosition"]);
        var rot = float.Parse(@event["SourceRotation"]);
        // 配对读条并发进入，串行化全部洪水状态变更，杜绝丢失更新
        lock (P5Draw__floodLock)
        {
            P5Draw__floodCount++;
            if (P5Draw_FloodDebug)
                accessory.Method.SendChat($"/e [洪水] #{P5Draw__floodCount} 读条 pos=({pos.X:F1},{pos.Z:F1}) rot={rot:F3}");
            // 矩形中心 = Boss位置 - 前方*偏移（矩形向后方延伸）
            var dir = new Vector3(MathF.Sin(rot), 0f, MathF.Cos(rot));
            var center = pos - dir * P5Draw_WaterBackOffset;
            var dp = DrawTools.Create(accessory, name: $"{P5Draw_DrawPrefix}_Water", position: center, rotation: rot, scale: new Vector2(P5Draw_WaterWidth, P5Draw_WaterLength), color: P5Draw_WaterColor.V4, delay: P5Draw_WaterDelayMs, duration: P5Draw_WaterDurationMs, scaleMode: ScaleMode.None);
            DrawTools.Send(accessory, P5Draw_DM, DrawTypeEnum.Rect, dp);
            // ── 洪水2穿1：每4个读条异向配对 ──
            if (P5Draw_EnableFloodSafe)
            {
                if (P5Draw__seqCount >= 4)
                    P5Draw__seqCount = 0;
                P5Draw__floodSeqRot[P5Draw__seqCount] = rot;
                P5Draw__seqCount++;
                if (rot < 0f && P5Draw__negCount < 2)
                {
                    P5Draw__floodNegPos[P5Draw__negCount] = pos;
                    P5Draw__floodNegRot[P5Draw__negCount] = rot;
                    P5Draw__negCount++;
                }
                else if (rot >= 0f && P5Draw__posCount < 2)
                {
                    P5Draw__floodPosPos[P5Draw__posCount] = pos;
                    P5Draw__floodPosRot[P5Draw__posCount] = rot;
                    P5Draw__posCount++;
                }

                if (P5Draw_FloodDebug)
                    accessory.Method.SendChat($"/e [洪水] 读条#{P5Draw__floodCount} rot={rot:F3} {(rot < 0f ? "负" : "正")} seq={P5Draw__seqCount} neg={P5Draw__negCount} pos={P5Draw__posCount}");
                if (P5Draw__negCount >= 1 && P5Draw__posCount >= 1 && P5Draw__negCount + P5Draw__posCount >= 4)
                {
                    P5Draw__floodGroupCount++;
                    if (P5Draw_FloodDebug)
                        accessory.Method.SendChat($"/e [洪水] 触发配对 groupCount={P5Draw__floodGroupCount} saved1={(P5Draw__savedFloodSafe1.HasValue ? "有" : "无")} midNode={P5Draw_EnableFloodMidNode}");
                    // 遍历所有 neg×pos 组合，取距场中最近的交点
                    Vector3? best = null;
                    float bestDist = float.MaxValue;
                    int bestNegIndex = -1, bestPosIndex = -1;
                    for (int ni = 0; ni < P5Draw__negCount; ni++)
                        for (int pi = 0; pi < P5Draw__posCount; pi++)
                        {
                            var dn = new Vector3(MathF.Sin(P5Draw__floodNegRot[ni]), 0f, MathF.Cos(P5Draw__floodNegRot[ni]));
                            var dpo = new Vector3(MathF.Sin(P5Draw__floodPosRot[pi]), 0f, MathF.Cos(P5Draw__floodPosRot[pi]));
                            var pt = P5Draw_LineIntersection2D(P5Draw__floodNegPos[ni], dn, P5Draw__floodPosPos[pi], dpo);
                            if (pt == null)
                                continue;
                            var d = Vector3.Distance(pt.Value, P5Draw_ArenaCenter);
                            if (d < bestDist)
                            {
                                best = pt.Value;
                                bestDist = d;
                                bestNegIndex = ni;
                                bestPosIndex = pi;
                            }
                        }

                    if (best == null || bestDist > P5Draw_FloodMaxDist)
                    {
                        if (P5Draw_FloodDebug)
                            accessory.Method.SendChat($"/e [洪水] 组{P5Draw__floodGroupCount} 交点距场中={bestDist:F1}m 超出阈值{P5Draw_FloodMaxDist:F1}m ✗");
                        // 该组交点无效，回滚 groupCount，避免占用有效组编号导致 组1保存/组2绘制 配对错位
                        P5Draw__floodGroupCount--;
                        P5Draw__negCount = 0;
                        P5Draw__posCount = 0;
                        P5Draw__seqCount = 0;
                        return;
                    }

                    var safePos = best.Value;
                    P5Draw__negCount = 0;
                    P5Draw__posCount = 0;
                    // 向场中偏移4米
                    var toCenter = P5Draw_ArenaCenter - safePos;
                    var toCenterLen = toCenter.Length();
                    if (toCenterLen > 0.001f)
                        safePos += toCenter / toCenterLen * 4f;
                    var midPos = P5Draw_TryBuildFloodMidNode(safePos, bestNegIndex, bestPosIndex, out var node) ? node : (Vector3? )null;
                    if (P5Draw_FloodDebug)
                    {
                        accessory.Method.SendChat($"/e [洪水] 组{P5Draw__floodGroupCount} 交点=({safePos.X:F1},{safePos.Z:F1}) 距场中={bestDist:F1}m ✓");
                        if (midPos.HasValue)
                            accessory.Method.SendChat($"/e [洪水] 离散中间节点=({midPos.Value.X:F1},{midPos.Value.Z:F1})");
                    }

                    if (P5Draw__floodGroupCount == 1)
                    {
                        P5Draw__savedFloodSafe1 = safePos;
                        P5Draw__savedFloodMid1 = midPos;
                    }
                    else if (P5Draw__floodGroupCount == 2)
                    {
                        // 新一轮地水寻路开始前清除上一轮的安全圈、路线点和箭头；_Water 危险矩形不匹配此名称。
                        accessory.Method.RemoveDraw($"^{P5Draw_DrawPrefix}_Flood.*");
                        if (P5Draw__savedFloodSafe1.HasValue && P5Draw_EnableFloodMidNode)
                        {
                            var routeMid = P5Draw__savedFloodMid1 ?? P5Draw_BuildFloodRouteMidFallback(safePos, P5Draw__savedFloodSafe1.Value);
                            P5Draw_DrawFloodRoute(accessory, safePos, routeMid, P5Draw__savedFloodSafe1.Value);
                        }
                        else
                        {
                            P5Draw_DrawFloodSafe(accessory, safePos, 2, P5Draw_Flood2DelayMs, P5Draw_Flood2DurationMs);
                            if (P5Draw__savedFloodSafe1.HasValue)
                                P5Draw_DrawFloodSafe(accessory, P5Draw__savedFloodSafe1.Value, 1, P5Draw_Flood1DelayMs, P5Draw_Flood1DurationMs);
                        }

                        P5Draw__savedFloodSafe1 = null;
                        P5Draw__savedFloodMid1 = null;
                    }

                    P5Draw__seqCount = 0;
                }
            }
        } // lock (_floodLock)
    }

    private bool P5Draw_TryBuildFloodMidNode(Vector3 safePos, int bestNegIndex, int bestPosIndex, out Vector3 node)
    {
        node = default;
        if (!P5Draw_EnableFloodMidNode || P5Draw__seqCount < 1 || bestNegIndex < 0 || bestPosIndex < 0)
            return false;
        var radius = Vector3.Distance(safePos, P5Draw_ArenaCenter);
        if (radius < 0.001f)
            return false;
        var firstWaveIsNeg = P5Draw__floodSeqRot[0] < 0f;
        var source = firstWaveIsNeg ? P5Draw__floodNegPos[bestNegIndex] : P5Draw__floodPosPos[bestPosIndex];
        var delta = safePos - P5Draw_ArenaCenter;
        if (MathF.Abs(delta.X) >= MathF.Abs(delta.Z))
        {
            var north = new Vector3(P5Draw_ArenaCenter.X, 0f, P5Draw_ArenaCenter.Z - radius);
            var south = new Vector3(P5Draw_ArenaCenter.X, 0f, P5Draw_ArenaCenter.Z + radius);
            node = Vector3.Distance(source, north) <= Vector3.Distance(source, south) ? north : south;
        }
        else
        {
            var west = new Vector3(P5Draw_ArenaCenter.X - radius, 0f, P5Draw_ArenaCenter.Z);
            var east = new Vector3(P5Draw_ArenaCenter.X + radius, 0f, P5Draw_ArenaCenter.Z);
            node = Vector3.Distance(source, west) <= Vector3.Distance(source, east) ? west : east;
        }

        return true;
    }

    private static Vector3 P5Draw_BuildFloodRouteMidFallback(Vector3 from, Vector3 to)
    {
        var fromDelta = from - P5Draw_ArenaCenter;
        var toDelta = to - P5Draw_ArenaCenter;
        var guideDelta = fromDelta + toDelta;
        if (guideDelta.Length() < 0.001f)
            guideDelta = toDelta.Length() >= fromDelta.Length() ? toDelta : fromDelta;
        var radius = MathF.Max(fromDelta.Length(), toDelta.Length());
        if (radius < 0.001f)
            return P5Draw_ArenaCenter;
        if (MathF.Abs(guideDelta.X) >= MathF.Abs(guideDelta.Z))
        {
            var north = new Vector3(P5Draw_ArenaCenter.X, 0f, P5Draw_ArenaCenter.Z - radius);
            var south = new Vector3(P5Draw_ArenaCenter.X, 0f, P5Draw_ArenaCenter.Z + radius);
            return Vector3.Distance(from, north) <= Vector3.Distance(from, south) ? north : south;
        }

        var west = new Vector3(P5Draw_ArenaCenter.X - radius, 0f, P5Draw_ArenaCenter.Z);
        var east = new Vector3(P5Draw_ArenaCenter.X + radius, 0f, P5Draw_ArenaCenter.Z);
        return Vector3.Distance(from, west) <= Vector3.Distance(from, east) ? west : east;
    }

    private void P5Draw_DrawFloodRoute(ScriptAccessory a, Vector3 safe2, Vector3 mid, Vector3 safe1)
    {
        var secondStart = Math.Max(0, P5Draw_Flood2DelayMs);
        var firstResolve = Math.Max(secondStart, P5Draw_Flood1DelayMs);
        var resolveInterval = Math.Max(1, P5Draw_Flood1DurationMs / 3);
        var secondResolve = firstResolve + resolveInterval;
        var endAt = Math.Max(secondStart + P5Draw_Flood2DurationMs, P5Draw_Flood1DelayMs + P5Draw_Flood1DurationMs);
        if (secondResolve > endAt)
            secondResolve = endAt;
        var displayDuration = endAt;
        var inactive = P5Draw_FloodRouteInactiveColor.V4;
        var active = P5Draw_FloodRouteStartColor.V4;
        var midActive = P5Draw_FloodRouteMidColor.V4;
        var finalActive = P5Draw_FloodRouteFinalColor.V4;
        // 底色是全路线预览：已走过的点/边在下一段指路开始时到期，当前及后续路线继续显示。
        P5Draw_DrawFloodRoutePoint(a, "Route2_Base", safe2, 1.35f, 0, Math.Max(0, firstResolve), inactive);
        P5Draw_DrawFloodRoutePoint(a, "RouteMid_Base", mid, 1.2f, 0, Math.Max(0, secondResolve), inactive);
        P5Draw_DrawFloodRoutePoint(a, "Route1_Base", safe1, 1.35f, 0, displayDuration, inactive);
        P5Draw_DrawFloodRouteLine(a, "Route_2_To_Mid_Base", safe2, mid, 0, Math.Max(0, secondResolve), inactive);
        P5Draw_DrawFloodRouteLine(a, "Route_Mid_To_1_Base", mid, safe1, 0, displayDuration, inactive);
        P5Draw_DrawFloodRoutePoint(a, "Route2_Active", safe2, 1.55f, secondStart, Math.Max(0, firstResolve - secondStart), active);
        P5Draw_DrawFloodGuideTo(a, "RouteGuide_To_2", safe2, secondStart, Math.Max(0, firstResolve - secondStart), active);
        P5Draw_DrawFloodRoutePoint(a, "RouteMid_Active", mid, 1.4f, firstResolve, Math.Max(0, secondResolve - firstResolve), midActive);
        P5Draw_DrawFloodRouteLine(a, "Route_2_To_Mid_Active", safe2, mid, firstResolve, Math.Max(0, secondResolve - firstResolve), midActive);
        P5Draw_DrawFloodGuideTo(a, "RouteGuide_To_Mid", mid, firstResolve, Math.Max(0, secondResolve - firstResolve), midActive);
        P5Draw_DrawFloodRoutePoint(a, "Route1_Active", safe1, 1.55f, secondResolve, Math.Max(0, endAt - secondResolve), finalActive);
        P5Draw_DrawFloodRouteLine(a, "Route_Mid_To_1_Active", mid, safe1, secondResolve, Math.Max(0, endAt - secondResolve), finalActive);
    }

    private void P5Draw_DrawFloodRoutePoint(ScriptAccessory a, string suffix, Vector3 pos, float radius, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0)
            return;
        var dp = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_Flood{suffix}", position: pos, scale: new Vector2(radius), color: color, delay: delayMs, duration: durationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(a, P5Draw_DM, DrawTypeEnum.Circle, dp);
    }

    private void P5Draw_DrawFloodGuideTo(ScriptAccessory a, string suffix, Vector3 target, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0)
            return;
        var dp = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_Flood{suffix}", owner: a.Data.Me, targetPosition: target, scale: new Vector2(1.5f), scaleMode: ScaleMode.YByDistance, color: color, delay: delayMs, duration: durationMs);
        DrawTools.Send(a, P5Draw_DMG, DrawTypeEnum.Displacement, dp);
    }

    private void P5Draw_DrawFloodRouteLine(ScriptAccessory a, string suffix, Vector3 from, Vector3 to, int delayMs, int durationMs, Vector4 color)
    {
        if (durationMs <= 0)
            return;
        var dp = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_Flood{suffix}", position: from, targetPosition: to, scale: new Vector2(0.8f), scaleMode: ScaleMode.YByDistance, color: color, delay: delayMs, duration: durationMs);
        DrawTools.Send(a, P5Draw_DMG, DrawTypeEnum.Arrow, dp);
    }

    private void P5Draw_DrawFloodSafe(ScriptAccessory a, Vector3 pos, int idx, int delayMs, int durationMs, Vector3? midPos = null)
    {
        if (P5Draw_FloodDebug)
            a.Method.SendChat($"/e [洪水] 绘制安全点{idx} pos=({pos.X:F1},{pos.Z:F1}) 延迟={delayMs}ms 持续={durationMs}ms");
        var dpSafe = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_FloodSafe{idx}", position: pos, scale: new Vector2(1.5f), color: new Vector4(0f, 1f, 0f, 1f), delay: delayMs, duration: durationMs, scaleMode: ScaleMode.None);
        DrawTools.Send(a, P5Draw_DM, DrawTypeEnum.Circle, dpSafe);
        var guideDelay = delayMs;
        var guideDuration = durationMs;
        if (midPos.HasValue && P5Draw_EnableFloodMidNode)
        {
            var midDuration = Math.Min(Math.Max(0, P5Draw_FloodMidNodeDurationMs), durationMs);
            if (midDuration > 0)
            {
                var dpMid = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_FloodMid{idx}", position: midPos.Value, scale: new Vector2(1.2f), color: new Vector4(0f, 1f, 0.4f, 1f), delay: delayMs, duration: midDuration, scaleMode: ScaleMode.None);
                DrawTools.Send(a, P5Draw_DM, DrawTypeEnum.Circle, dpMid);
                var dpMidGuide = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_FloodMidGuide{idx}", owner: a.Data.Me, targetPosition: midPos.Value, scale: new Vector2(1.5f), scaleMode: ScaleMode.YByDistance, color: new Vector4(0f, 1f, 0.4f, 1f), delay: delayMs, duration: midDuration);
                DrawTools.Send(a, P5Draw_DMG, DrawTypeEnum.Displacement, dpMidGuide);
                guideDelay += midDuration;
                guideDuration -= midDuration;
            }
        }

        if (guideDuration <= 0)
            return;
        var dpGuide = DrawTools.Create(a, name: $"{P5Draw_DrawPrefix}_FloodGuide{idx}", owner: a.Data.Me, targetPosition: pos, scale: new Vector2(1.5f), scaleMode: ScaleMode.YByDistance, color: new Vector4(0f, 1f, 1f, 1f), delay: guideDelay, duration: guideDuration);
        DrawTools.Send(a, P5Draw_DMG, DrawTypeEnum.Displacement, dpGuide);
    }

    private const int P5Draw_MAXIMUM_DURATION = 7200000;
    private static Vector3 P5Draw_RotationToDirection(float radians)
    {
        return new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians));
    }

    private static int P5Draw_PositiveMod(int value, int mod)
    {
        return (value % mod + mod) % mod;
    }

    private static Vector3? P5Draw_LineIntersection2D(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2)
    {
        var crossD = d1.X * d2.Z - d1.Z * d2.X;
        if (MathF.Abs(crossD) < 0.0001f)
            return null;
        var delta = p2 - p1;
        var t = (delta.X * d2.Z - delta.Z * d2.X) / crossD;
        return new Vector3(p1.X + t * d1.X, 0f, p1.Z + t * d1.Z);
    }

    private static int P5Draw_DurationMs(Event @event, int fallback = 5000)
    {
        return int.TryParse(@event["DurationMilliseconds"], out var d) && d > 0 ? d : fallback;
    }
#endregion P5 绘制与指路
#endregion 灵视版基础脚本与范围绘制
#region 统一生命周期与任务清理
    private ScriptAccessory _runtimeAccessory;
    [ScriptMethod(name: "通用 团灭后重置并清除整合脚本绘制", eventType: EventTypeEnum.Director,
        eventCondition: ["Command:40000005"], userControl: false)]
    public void OnPartyWipe(Event ev, ScriptAccessory accessory)
    {
        // Director.Wipe：不等待重新挑战。沿用统一Init取消本脚本旧代次、延迟任务和回调状态。
        Init(accessory);
        // Init内部使用RemoveDraw(".*")，默认仅清除本整合脚本的绘制。
    }

    /// <summary>先清除上一轮绘图，再初始化状态，避免初始化末尾删掉并发事件的新指路。</summary>
    public void Init(ScriptAccessory accessory)
    {
        _runtimeAccessory = accessory;
        ScriptRuntime.Reset(accessory);
        accessory.Method.ClearFrameworkUpdateAction(this);
        accessory.Method.RemoveDraw(".*");
        InitBase(accessory);
        P1Guide_Init(accessory);
        P3Guide_Init(accessory);
        P4Guide_Init(accessory);
        P5Draw_Init(accessory);
    }

    private void StopPreviousPhase(ScriptAccessory accessory, int enteringPhase)
    {
        ScriptRuntime.Reset(accessory);
        if (enteringPhase >= 4)
        {
            P3Guide__runId++;
            P3Guide__udmP3Param.Reset(accessory);
            accessory.Method.ClearFrameworkUpdateAction(this);
        }

        if (enteringPhase >= 5)
        {
            P4Guide__generation++;
            P4Guide_ResetP4State();
            P4Guide__phase = P4Guide_Phase.Done;

        }
    }

    public void Dispose()
    {
        var accessory = _runtimeAccessory;
        if (accessory == null)
            return;
        _runtimeAccessory = null;
        ScriptRuntime.Stop(accessory);
        P5Draw_ResetForsakenGuide(accessory);
        P3Guide__runId++;
        P4Guide__generation++;
        P4Guide_ResetP4State();
        P5Draw_ResetTowerGuideState(true);
        P3Guide__udmP3Param.Reset(accessory);
        accessory.Method.ClearFrameworkUpdateAction(this);
        accessory.Method.RemoveDraw(".*");
        // 等待事件处理结束后释放信号量，避免卸载时有线程仍在 WaitAny。
        ScriptRuntime.WhenIdle(accessory, () =>
        {
            flagrantFireObfuscationSemaphore.Dispose();
            flagrantFireIconSemaphore.Dispose();
            phase1sub2_waveCannonSemaphore.Dispose();
            // P2 保留原版同步等待，不由整合任务追踪；句柄随原事件及脚本对象回收。
            phase3sub2_fireCrystalSemaphore.Dispose();
            phase3sub2_waterCrystalSemaphore.Dispose();
            phase3sub3_bigBangSemaphore.Dispose();
            shenaniganSemaphore.Dispose();
            P1Guide__xmlIceFireReady.Dispose();
            P3Guide__udmP3Param.一运状态记录.Dispose();
            P3Guide__udmP3Param.一运水晶记录.Dispose();
            P3Guide__udmP3Param.一水火准备.Dispose();
            P3Guide__udmP3Param.二运状态记录.Dispose();
            P3Guide__udmP3Param.外黑洞获取完毕.Dispose();
            P3Guide__udmP3Param.黑洞轮数增加完毕.Dispose();
            P3Guide__udmP3Param.凯夫卡方位获取完毕.Dispose();
            P3Guide__udmP3Param.黑洞接线任务准备.Dispose();
        });
    }
}
#endregion 统一生命周期与任务清理
#region 共用解析、绘图与P3状态工具
public static class AccessoryTools
{
    public static void tts(this ScriptAccessory accessory, string text)
    {
        accessory.TTS(text);
    }

    public static void TextInfo(this ScriptAccessory accessory, string text, int duration, bool isWarning = false)
    {
        if (!DancingMadIntegrated.EnablePrompts)
            return;
        if (isWarning)
            accessory.Method.TextInfo(text, duration, true);
        else
            accessory.Method.TextInfo(text, duration);
    }

    public static void TTS(this ScriptAccessory accessory, string text)
    {
        if (DancingMadIntegrated.EnableVanillaTts)
            accessory.Method.TTS(text);
        else if (DancingMadIntegrated.EnableDailyRoutinesTts)
            accessory.Method.SendChat($"/pdr tts {text}");
    }

    public static void TTS(this ScriptAccessory accessory, string text, int rate)
    {
        if (DancingMadIntegrated.EnableVanillaTts)
            accessory.Method.TTS(text, rate);
        else if (DancingMadIntegrated.EnableDailyRoutinesTts)
            accessory.Method.SendChat($"/pdr tts {text}");
    }

    public static void Debug(this ScriptAccessory sa, object message)
    {
        if (!DancingMadIntegrated.P1Guide_DebugEnabled)
            return;
        sa.Method.SendChat($"/e [Kefka] {message}");
    }
}

public static class EventExtensions
{
    public static float SourceRotation(this Event evt) => JsonConvert.DeserializeObject<float>(evt["SourceRotation"]);
    public static bool TryParseObjectId(string? raw, out uint id)
    {
        id = 0;
        if (!TryParseObjectId64(raw, out var parsed) || parsed > uint.MaxValue)
            return false;
        id = (uint)parsed;
        return true;
    }

    public static bool TryParseObjectId64(string? raw, out ulong id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        raw = raw.Trim();
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            raw = raw[2..];
        return ulong.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
    }

    private static bool TryParseUIntAny(string? raw, out uint id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        raw = raw.Trim();
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return uint.TryParse(raw[2..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out id);
        }

        if (raw.Any(c => c is >= 'A' and <= 'F' or >= 'a' and <= 'f'))
        {
            return uint.TryParse(raw, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out id);
        }

        return uint.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id);
    }

    public static uint ActionId(this Event evt) => JsonConvert.DeserializeObject<uint>(evt["ActionId"]);
    public static uint DataId(this Event evt) => JsonConvert.DeserializeObject<uint>(evt["DataId"]);
    public static uint StatusId(this Event evt)
    {
        if (TryParseUIntAny(evt["StatusID"], out var id))
            return id;
        if (TryParseUIntAny(evt["StatusId"], out id))
            return id;
        if (TryParseUIntAny(evt["ActionId"], out id))
            return id;
        return 0;
    }

    public static double Duration(this Event evt)
    {
        return double.TryParse(evt["Duration"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var duration) ? duration : 0.0;
    }

    public static uint SourceId(this Event evt) => TryParseObjectId(evt["SourceId"], out var id) ? id : 0;
    public static uint TargetId(this Event evt) => TryParseObjectId(evt["TargetId"], out var id) ? id : 0;
    public static uint IconId(this Event evt) => TryParseObjectId(evt["Id"], out var id) ? id : 0;
    public static Vector3 SourcePosition(this Event evt) => ParseVector3(evt["SourcePosition"]);
    public static Vector3 TargetPosition(this Event evt) => ParseVector3(evt["TargetPosition"]);
    private static Vector3 ParseVector3(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Vector3.Zero;
        raw = raw.Trim();
        try
        {
            return JsonConvert.DeserializeObject<Vector3>(raw);
        }
        catch
        {
        }

        try
        {
            float x = ExtractFloat(raw, "X");
            float y = ExtractFloat(raw, "Y");
            float z = ExtractFloat(raw, "Z");
            return new Vector3(x, y, z);
        }
        catch
        {
            return Vector3.Zero;
        }
    }

    private static float ExtractFloat(string raw, string key)
    {
        var pattern = $@"{key}\s*[:=]\s*(-?\d+(?:[\.,]\d+)?)";
        var match = System.Text.RegularExpressions.Regex.Match(raw, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success)
            return 0f;
        var value = match.Groups[1].Value.Replace(',', '.');
        return float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static uint Id0(this Event ev)
    {
        return TryParseObjectId(ev["Id"], out var id) ? id : 0;
    }

    public static uint DurationMilliseconds(this Event @event)
    {
        return JsonConvert.DeserializeObject<uint>(@event["DurationMilliseconds"]);
    }
}

internal class PriorityDict
{
    // ReSharper disable once NullableWarningSuppressionIsUsed
    public Dictionary<int, int> Priorities { get; set; } = null!;
    public string Annotation { get; set; } = "";
    public int ActionCount { get; set; } = 0;

    private static readonly List<string> Role = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];
    public void Init(ScriptAccessory sa, string annotation, int partyNum = 8, bool refreshActionCount = true)
    {
        Priorities = new Dictionary<int, int>();
        for (var i = 0; i < partyNum; i++)
        {
            Priorities.Add(i, 0);
        }

        Annotation = annotation;
        if (refreshActionCount)
            ActionCount = 0;
    }

    /// <summary>
    /// 为特定Key增加优先级
    /// </summary>
    /// <param name = "idx">key</param>
    /// <param name = "priority">优先级数值</param>
    public void AddPriority(int idx, int priority)
    {
        Priorities[idx] += priority;
    }

    /// <summary>
    /// 从Priorities中找到升序排列中间的数值，得到新的Dict返回
    /// </summary>
    /// <param name = "skip">跳过skip个元素。若从第二个开始取，skip=1</param>
    /// <param name = "num"></param>
    /// <param name = "descending">降序排列，默认为false</param>
    /// <returns></returns>
    public List<KeyValuePair<int, int>> SelectMiddlePriorityIndices(int skip, int num, bool descending = false)
    {
        if (Priorities.Count < skip + num)
            return new List<KeyValuePair<int, int>>();
        IEnumerable<KeyValuePair<int, int>> sortedPriorities;
        if (descending)
        {
            // 根据值从大到小降序排序，并取前num个键
            sortedPriorities = Priorities.OrderByDescending(pair => pair.Value) // 先根据值排列
            .ThenBy(pair => pair.Key) // 再根据键排列
            .Skip(skip) // 跳过前skip个元素
            .Take(num); // 取前num个键值对
        }
        else
        {
            // 根据值从小到大升序排序，并取前num个键
            sortedPriorities = Priorities.OrderBy(pair => pair.Value) // 先根据值排列
            .ThenBy(pair => pair.Key) // 再根据键排列
            .Skip(skip) // 跳过前skip个元素
            .Take(num); // 取前num个键值对
        }

        return sortedPriorities.ToList();
    }

    /// <summary>
    /// 从Priorities中找到升序排列第idx位的数据，得到新的Dict返回
    /// </summary>
    /// <param name = "idx"></param>
    /// <param name = "descending">降序排列，默认为false</param>
    /// <returns></returns>
    public KeyValuePair<int, int> SelectSpecificPriorityIndex(int idx, bool descending = false)
    {
        var sortedPriorities = SelectMiddlePriorityIndices(0, Priorities.Count, descending);
        return sortedPriorities[idx];
    }

    /// <summary>
    /// 一次性增加优先级数值
    /// 通常适用于特殊优先级（如H-T-D-H）
    /// </summary>
    /// <param name = "priorities"></param>
    public void AddPriorities(List<int> priorities)
    {
        if (Priorities.Count != priorities.Count)
            throw new ArgumentException("输入的列表与内部设置长度不同");
        for (var i = 0; i < Priorities.Count; i++)
            AddPriority(i, priorities[i]);
    }

    /// <summary>
    /// 输出优先级字典的Key与优先级
    /// </summary>
    /// <returns></returns>
    public string ShowPriorities(bool showJob = true)
    {
        var str = $"{Annotation} ({ActionCount}-th) 优先级字典：\n";
        if (Priorities.Count == 0)
        {
            str += $"PriorityDict Empty.\n";
            return str;
        }

        foreach (var pair in Priorities)
        {
            str += $"Key {pair.Key} {(showJob ? $"({Role[pair.Key]})" : "")}, Value {pair.Value}\n";
        }

        return str;
    }
}

internal class UDMP3Params
{
    public bool Debugging = true;
    public int 当前阶段 = 0;
    public ulong ObjectId_卡奥斯 = 0;
    public ulong ObjectId_艾克斯迪司 = 0;
    public bool 拉艾克斯迪司的是MT = false;
    public string 判断防火墙目标Framework = "";
    public int 上一次防火墙状态 = 0;
    public bool 防火墙已开启 = false;
    // ---- 一运 ----
    public bool 是长火 = false;
    public int 一运状态记录次数 = 0;
    public int 火水晶方位 = -1;
    public int 水水晶方位 = -1;
    public int 风水晶方位 = -1;
    public int 无水晶方位 = -1;
    public List<KeyValuePair<int, int>> 火组 = new();
    public List<KeyValuePair<int, int>> 水组 = new();
    public List<KeyValuePair<int, int>> 风组 = new();
    public ManualResetEvent 一运状态记录 = new(false);
    public ManualResetEvent 一运水晶记录 = new(false);
    public ManualResetEvent 一水火准备 = new(false);
    public int 一水火指路与绘图时间 = 10000;
    public int 二水火指路与绘图时间 = 9000;
    public int 真空波指路时间 = 7000;
    // ---- 二运 ----
    public int 二运状态记录次数 = 0;
    public ManualResetEvent 二运状态记录 = new(false);
    public int 黑洞轮数 = 0;
    public int 黑洞喷射轮数 = 0;
    public bool 玩家正在接线 = false;
    public Dictionary<ulong, (int round, int region, int relativeRegion, bool hasTether)> 黑洞字典 = new();
    public ManualResetEvent 外黑洞获取完毕 = new(false);
    public ManualResetEvent 黑洞轮数增加完毕 = new(false);
    public ManualResetEvent 凯夫卡方位获取完毕 = new(false);
    public int 凯夫卡方位 = 0;
    public int 冰封北方位 = -1;
    public int 西塔方位 = -1;
    public int 东塔方位 = -1;
    public bool 分摊点TN = false;
    public bool 绘制冰封引导路径 = false;
    public bool 是第一次分摊 = false;
    public Vector3 第二枚黄圈引导位置 = new Vector3(100, 0, 100);
    public Vector3 第一次轰击位置 = new Vector3(0, 0, 0);
    public bool 获得过第一个黑洞状态 = false;
    public bool 黑洞已出现 = false;
    public bool 黑洞三麻取反 = false;
    public bool 混沌泥土最末 = false;
    public List<(int playerIdx, List<int> realRegions, List<ulong> blackHoles, string name)> 当前黑洞接线任务 = [];
    public ManualResetEvent 黑洞接线任务准备 = new(false);
    public int 黑洞接线任务版本 = 0;
    public int 黑洞接线范围绘图已消费版本 = 0;
    public int 黑洞接线TTS已消费版本 = 0;
    public int 黑洞接线指路已消费版本 = 0;
    public List<接线Framework元素> 接线FrameworkList = [];
    public string 当前接线任务Framework = "";
    public void Reset(ScriptAccessory sa)
    {
        当前阶段 = 0;
        // 一运
        是长火 = false;
        一运状态记录次数 = 0;
        火水晶方位 = -1;
        水水晶方位 = -1;
        风水晶方位 = -1;
        无水晶方位 = -1;
        拉艾克斯迪司的是MT = false;
        sa.Method.UnregistFrameworkUpdateAction(判断防火墙目标Framework);
        判断防火墙目标Framework = "";
        上一次防火墙状态 = 0;
        防火墙已开启 = false;
        ObjectId_卡奥斯 = 0;
        ObjectId_艾克斯迪司 = 0;
        一运状态记录.Reset();
        一运水晶记录.Reset();
        一水火准备.Reset();
        火组 = new();
        水组 = new();
        风组 = new();
        一水火指路与绘图时间 = 10000;
        二水火指路与绘图时间 = 9000;
        真空波指路时间 = 7000;
        // 二运
        二运状态记录次数 = 0;
        二运状态记录.Reset();
        黑洞轮数 = 0;
        黑洞喷射轮数 = 0;
        玩家正在接线 = false;
        黑洞字典 = new Dictionary<ulong, (int round, int region, int relativeRegion, bool hasTether)>();
        外黑洞获取完毕.Reset();
        黑洞轮数增加完毕.Reset();
        凯夫卡方位获取完毕.Reset();
        凯夫卡方位 = 0;
        冰封北方位 = -1;
        西塔方位 = -1;
        东塔方位 = -1;
        分摊点TN = false;
        绘制冰封引导路径 = false;
        是第一次分摊 = false;
        第二枚黄圈引导位置 = new Vector3(100, 0, 100);
        第一次轰击位置 = new Vector3(0, 0, 0);
        获得过第一个黑洞状态 = false;
        黑洞已出现 = false;
        黑洞三麻取反 = false;
        混沌泥土最末 = false;
        当前黑洞接线任务 = [];
        黑洞接线任务准备.Reset();
        黑洞接线任务版本 = 0;
        黑洞接线范围绘图已消费版本 = 0;
        黑洞接线TTS已消费版本 = 0;
        黑洞接线指路已消费版本 = 0;
        foreach (var fw in 接线FrameworkList)
        {
            if (fw.FwHandle != "")
                sa.Method.UnregistFrameworkUpdateAction(fw.FwHandle);
        }

        接线FrameworkList.Clear();
        if (当前接线任务Framework != "")
            sa.Method.UnregistFrameworkUpdateAction(当前接线任务Framework);
        当前接线任务Framework = "";
        sa.DebugMsg($"绝妖星乱舞 P3 参数重置");
    }
}

internal static class P3AExtension
{
    public static bool 一运状态记录完毕(this UDMP3Params prm) => prm.一运状态记录次数 == 12;
    public static bool 水晶状态记录完毕(this UDMP3Params prm) => prm is { 火水晶方位: >= 0, 水水晶方位: >= 0, 风水晶方位: >= 0 };
    public static void 成员分组(this UDMP3Params prm, ScriptAccessory sa, PriorityDict pd)
    {
        prm.火组.Clear();
        prm.水组.Clear();
        prm.风组.Clear();
        prm.风组.Add(pd.SelectSpecificPriorityIndex(0)); // 顺风
        prm.风组.Add(pd.SelectSpecificPriorityIndex(1)); // 逆风
        prm.风组.Add(pd.SelectSpecificPriorityIndex(2)); // 顺风
        prm.风组.Add(pd.SelectSpecificPriorityIndex(3)); // 逆风
        prm.火组.Add(pd.SelectSpecificPriorityIndex(4));
        prm.火组.Add(pd.SelectSpecificPriorityIndex(5));
        prm.水组.Add(pd.SelectSpecificPriorityIndex(6));
        prm.水组.Add(pd.SelectSpecificPriorityIndex(7));
        // 再按 KVP.value 的个位数大小进行 sort，小的在前
        prm.风组.Sort((a, b) => a.Value.GetDecimalDigit(0).CompareTo(b.Value.GetDecimalDigit(0)));
        prm.火组.Sort((a, b) => a.Value.GetDecimalDigit(0).CompareTo(b.Value.GetDecimalDigit(0)));
        prm.水组.Sort((a, b) => a.Value.GetDecimalDigit(0).CompareTo(b.Value.GetDecimalDigit(0)));
    }

    public static bool 当前轮为火(this UDMP3Params prm) // 第一轮 XOR 是长火
 => prm.当前阶段 == 3100 ^ prm.是长火;
    public static bool 需要背对(this UDMP3Params prm, int pdValue) // 混沌之风，背对击退距离减半
 => pdValue.GetDecimalDigit(1) == 1;
    public static Vector3 基于水晶旋转(this UDMP3Params prm, Vector3 basePos, int crystalRegion)
    {
        var center = new Vector3(100, 0, 100);
        return basePos.RotateAndExtend(center, (crystalRegion * 90f).DegToRad());
    }

    public static int 查询组序(this UDMP3Params prm, List<KeyValuePair<int, int>> group, int myIndex) => group.FindIndex(kvp => kvp.Key == myIndex);
    public static bool 水组有近战(this UDMP3Params prm, ScriptAccessory sa)
    {
        bool result = false;
        foreach (var kvp in prm.水组)
            result |= kvp.Key % 4 <= 1;
        sa.DebugMsg($"水组 {(result ? "有" : "无")} 近战");
        return result;
    }
}

internal static class P3BExtension
{
    public static bool 二运状态记录完毕(this UDMP3Params prm) => prm.二运状态记录次数 == 10;
    public static int 巨大凯夫卡方位获取(this UDMP3Params prm, ScriptAccessory sa, bool cwFromA = true)
    {
        var obj = sa.GetByDataId(19504u).FirstOrDefault();
        if (obj == null)
        {
            sa.DebugMsg($"获取失败");
            return 0;
        }

        // ? A顺计数 : C逆计数
        var region = cwFromA ? (obj.Rotation.RadianToRegion(8, 4, isDiagDiv: true, isCw: true) + 4) % 8 : (obj.Rotation.RadianToRegion(8, isDiagDiv: true) + 4) % 8;
        // prm.凯夫卡方位 = region;
        sa.DebugMsg($"凯夫卡方位 {region} {(cwFromA ? "A顺" : "C逆")}");
        return region;
    }

    public static (int attackRegion, int safeRegion) 巨大凯夫卡半场刀方向(this UDMP3Params prm, ScriptAccessory sa, bool isRightHand)
    {
        // A顺，
        var bossRegion = prm.凯夫卡方位;
        var attackRegion = (bossRegion + 8 + (isRightHand ? -2 : 2)) % 8;
        var safeRegion = (bossRegion + 8 + (isRightHand ? 2 : -2)) % 8;
        sa.DebugMsg($"攻击 {attackRegion} 安全 {safeRegion} A顺");
        return (attackRegion, safeRegion);
    }

    public static Vector3 基于凯夫卡旋转(this UDMP3Params prm, Vector3 basePos, int bossRegion)
    {
        var center = new Vector3(100, 0, 100);
        return basePos.RotateAndExtend(center, (bossRegion * 45f).DegToRad());
    }

    public static bool 需要踩塔(this UDMP3Params prm, int myIndex)
    {
        // 分摊TN 我是TN 我分摊 false
        // 分摊TN 我是D  我踩塔 true
        // 分摊D  我是TN 我踩塔 true
        // 分摊D  我是TN 我分摊 false
        return prm.分摊点TN ^ (myIndex <= 3);
    }
}

internal class 接线Framework元素
{
    public string Name { get; init; } = "";
    public string TaskName { get; init; } = "";
    public int PlayerIndex { get; init; }
    public string FwHandle { get; set; } = "";
    public bool Tethered { get; set; } = false;
    public ulong BlackHoleId { get; init; }
    public ulong PlayerObjId { get; init; }
    public Vector3 GuidePos { get; init; }
    public bool 去接线指路已绘制 { get; set; } = false;
    public ulong 上一次接线目标 { get; set; } = 0;
    public string 上一次去接线指路绘图名 { get; set; } = "";
    public string 上一次接线目标列表 { get; set; } = "";
    public bool 上一次黑洞存在状态 { get; set; } = true;
    public string 去接线指路绘图名前缀 => $"绘制黑洞接线 {TaskName} G去接线 {Name}";
}

internal static class IbcHelper
{
    public static IGameObject? GetById(this ScriptAccessory sa, ulong gameObjectId)
    {
        return sa.Data.Objects.SearchById(gameObjectId);
    }

    public static IEnumerable<IGameObject?> GetByDataId(this ScriptAccessory sa, uint dataId)
    {
        return sa.Data.Objects.Where(x => x.DataId == dataId);
    }

    public static List<ulong> GetTetherSource(this ScriptAccessory sa, IBattleChara? battleChara, uint tetherId)
    {
        List<ulong> tetherSourceId = [];
        if (battleChara == null || !battleChara.IsValid())
            return[];
        unsafe
        {
            BattleChara* chara = (BattleChara*)battleChara.Address;
            var tetherList = chara->Vfx.Tethers;
            foreach (var tether in tetherList)
            {
                if (tether.Id != tetherId)
                    continue;
                tetherSourceId.Add(tether.TargetId.ObjectId);
            }
        }

        return tetherSourceId;
    }
}

internal static class MathTools
{
    public static float DegToRad(this float deg) => (deg + 360f) % 360f / 180f * float.Pi;
    /// <summary>
    /// 获得任意点与中心点的弧度值，以(0, 0, 1)方向为0，以(1, 0, 0)方向为pi/2。
    /// 即，逆时针方向增加。
    /// </summary>
    /// <param name = "point">任意点</param>
    /// <param name = "center">中心点</param>
    /// <returns></returns>
    public static float GetRadian(this Vector3 point, Vector3 center) => MathF.Atan2(point.X - center.X, point.Z - center.Z);
    /// <summary>
    /// 获得任意点与中心点的长度。
    /// </summary>
    /// <param name = "point">任意点</param>
    /// <param name = "center">中心点</param>
    /// <returns></returns>
    public static float GetLength(this Vector3 point, Vector3 center) => new Vector2(point.X - center.X, point.Z - center.Z).Length();
    /// <summary>
    /// 将任意点以中心点为圆心，逆时针旋转并延长。
    /// </summary>
    /// <param name = "point">任意点</param>
    /// <param name = "center">中心点</param>
    /// <param name = "radian">旋转弧度</param>
    /// <param name = "length">基于该点延伸长度</param>
    /// <returns></returns>
    public static Vector3 RotateAndExtend(this Vector3 point, Vector3 center, float radian, float length = 0)
    {
        var baseRad = point.GetRadian(center);
        var baseLength = point.GetLength(center);
        var rotRad = baseRad + radian;
        return new Vector3(center.X + MathF.Sin(rotRad) * (length + baseLength), center.Y, center.Z + MathF.Cos(rotRad) * (length + baseLength));
    }

    /// <summary>
    /// 获得某角度所在划分区域
    /// </summary>
    /// <param name = "radian">输入弧度</param>
    /// <param name = "regionNum">区域划分数量</param>
    /// <param name = "baseRegionIdx">0度所在区域的初始Idx</param>>
    /// <param name = "isDiagDiv">是否为斜分割，默认为false</param>
    /// <param name = "isCw">是否顺时针增加，默认为false</param>
    /// <returns></returns>
    public static int RadianToRegion(this float radian, int regionNum, int baseRegionIdx = 0, bool isDiagDiv = false, bool isCw = false)
    {
        var sepRad = float.Pi * 2 / regionNum;
        var inputAngle = radian * (isCw ? -1 : 1) + (isDiagDiv ? sepRad / 2 : 0);
        var rad = (inputAngle + 4 * float.Pi) % (2 * float.Pi);
        return ((int)Math.Floor(rad / sepRad) + baseRegionIdx + regionNum) % regionNum;
    }

    /// <summary>
    /// 获取给定整数的指定位数
    /// </summary>
    /// <param name = "val">给定数值</param>
    /// <param name = "x">对应位数，个位为0</param>
    /// <returns>返回指定位的数字，如果x超出范围返回0</returns>
    public static int GetDecimalDigit(this int val, int x) => (int)(Math.Abs(val) / Math.Pow(10, x) % 10);
}

internal static class IndexHelper
{
    private static readonly string[] Role8 = ["MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4"];
    private static readonly string[] Role4 = ["T", "H", "D1", "D2"];
    /// <summary>
    /// 输入玩家dataId，获得对应的位置index
    /// </summary>
    /// <param name = "pid">玩家SourceId</param>
    /// <param name = "sa"></param>
    /// <returns>该玩家对应的位置index</returns>
    public static int GetPlayerIdIndex(this ScriptAccessory sa, uint pid)
    {
        // 获得玩家 IDX
        return sa.Data.PartyList.IndexOf(pid);
    }

    /// <summary>
    /// 获得主视角玩家对应的位置index
    /// </summary>
    /// <param name = "sa"></param>
    /// <returns>主视角玩家对应的位置index</returns>
    public static int GetMyIndex(this ScriptAccessory sa)
    {
        return sa.Data.PartyList.IndexOf(sa.Data.Me);
    }

    /// <summary>
    /// 输入玩家dataId，获得对应的位置称呼，输出字符仅作文字输出用
    /// </summary>
    /// <param name = "pid">玩家SourceId</param>
    /// <param name = "sa"></param>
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
    /// <param name = "idx">位置index</param>
    /// <param name = "fourPeople">是否为四人迷宫</param>
    /// <param name = "sa"></param>
    /// <returns></returns>
    public static string GetPlayerJobByIndex(this ScriptAccessory sa, int idx, bool fourPeople = false)
    {
        if (idx < 0 || idx >= 8 || (fourPeople && idx >= 4))
            return "Unknown";
        return fourPeople ? Role4[idx] : Role8[idx];
    }
}

internal static class DrawTools
{
    /// <summary>
    /// 返回绘图
    /// </summary>
    /// <param name = "sa"></param>
    /// <param name = "ownerObj">绘图基准，可为UID或位置</param>
    /// <param name = "targetObj">绘图指向目标，可为UID或位置</param>
    /// <param name = "delay">延时delay ms出现</param>
    /// <param name = "destroy">绘图自出现起，经destroy ms消失</param>
    /// <param name = "name">绘图名称</param>
    /// <param name = "radian">绘制图形弧度范围</param>
    /// <param name = "rotation">绘制图形旋转弧度，以owner面前为基准，逆时针增加</param>
    /// <param name = "width">绘制图形宽度，部分图形可保持与长度一致</param>
    /// <param name = "length">绘制图形长度，部分图形可保持与宽度一致</param>
    /// <param name = "innerWidth">绘制图形内宽，部分图形可保持与长度一致</param>
    /// <param name = "innerLength">绘制图形内长，部分图形可保持与宽度一致</param>
    /// <param name = "drawModeEnum">绘图方式</param>
    /// <param name = "drawTypeEnum">绘图类型</param>
    /// <param name = "color">使用颜色</param>
    /// <param name = "byTime">动画效果随时间填充</param>
    /// <param name = "byY">动画效果随距离变更</param>
    /// <param name = "draw">是否直接绘图</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawOwnerBase(this ScriptAccessory sa, object ownerObj, object targetObj, int delay, int destroy, string name, float radian, float rotation, float width, float length, float innerWidth, float innerLength, DrawModeEnum drawModeEnum, DrawTypeEnum drawTypeEnum, Vector4 color, bool byTime = false, bool byY = false, bool draw = true)
    {
        var dp = DrawTools.Create(sa, name: name, scale: new Vector2(width, length), innerScale: new Vector2(innerWidth, innerLength), radian: radian, rotation: rotation, color: color, delay: delay, duration: destroy);
        dp.ScaleMode |= byTime ? ScaleMode.ByTime : ScaleMode.None;
        dp.ScaleMode |= byY ? ScaleMode.YByDistance : ScaleMode.None;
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

        if (draw)
            DrawTools.Send(sa, drawModeEnum, drawTypeEnum, dp);
        return dp;
    }

    /// <summary>
    /// 返回指路绘图
    /// </summary>
    /// <param name = "sa"></param>
    /// <param name = "ownerObj">出发点</param>
    /// <param name = "targetObj">结束点</param>
    /// <param name = "delay">延时</param>
    /// <param name = "destroy">消失时间</param>
    /// <param name = "name">绘图名字</param>
    /// <param name = "rotation">箭头旋转角度</param>
    /// <param name = "width">箭头宽度</param>
    /// <param name = "color">使用颜色</param>
    /// <param name = "draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawGuidance(this ScriptAccessory sa, object ownerObj, object targetObj, int delay, int destroy, string name, Vector4 color, float rotation = 0, float width = 1f, bool draw = true, bool preserveColor = false)
    {
        var dp = sa.DrawOwnerBase(ownerObj, targetObj, delay, destroy, name, 0, rotation, width, width, 0, 0, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, color, false, true, false);
        if (draw)
            Send(sa, DrawModeEnum.Imgui, DrawTypeEnum.Displacement, dp, preserveColor: preserveColor);
        return dp;
    }

    public static DrawPropertiesEdit DrawGuidance(this ScriptAccessory sa, object targetObj, int delay, int destroy, string name, Vector4 color, float rotation = 0, float width = 1f, bool draw = true, bool preserveColor = false) => sa.DrawGuidance((ulong)sa.Data.Me, targetObj, delay, destroy, name, color, rotation, width, draw, preserveColor);
    /// <summary>
    /// 返回圆形绘图
    /// </summary>
    /// <param name = "sa"></param>
    /// <param name = "ownerObj">圆心</param>
    /// <param name = "delay">延时</param>
    /// <param name = "destroy">消失时间</param>
    /// <param name = "name">绘图名字</param>
    /// <param name = "scale">圆形径长</param>
    /// <param name = "byTime">是否随时间扩充</param>
    /// <param name = "color">使用颜色</param>
    /// <param name = "draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawCircle(this ScriptAccessory sa, object ownerObj, int delay, int destroy, string name, float scale, Vector4 color, bool byTime = false, bool draw = true) => sa.DrawOwnerBase(ownerObj, 0, delay, destroy, name, 2 * float.Pi, 0, scale, scale, 0, 0, DrawModeEnum.Default, DrawTypeEnum.Circle, color, byTime, false, draw);
    /// <summary>
    /// 返回线型绘图
    /// </summary>
    /// <param name = "sa"></param>
    /// <param name = "ownerObj">线条起始</param>
    /// <param name = "targetObj">线条目标</param>
    /// <param name = "delay">延时</param>
    /// <param name = "destroy">消失时间</param>
    /// <param name = "name">绘图名字</param>
    /// <param name = "rotation">旋转角度</param>
    /// <param name = "width">线条宽度</param>
    /// <param name = "length">线条长度</param>
    /// <param name = "byTime">是否随时间扩充</param>
    /// <param name = "byY">是否随距离扩充</param>
    /// <param name = "color">使用颜色</param>
    /// <param name = "draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawLine(this ScriptAccessory sa, object ownerObj, object targetObj, int delay, int destroy, string name, float rotation, float width, float length, Vector4 color, bool byTime = false, bool byY = false, bool draw = true) => sa.DrawOwnerBase(ownerObj, targetObj, delay, destroy, name, 1, rotation, width, length, 0, 0, DrawModeEnum.Default, DrawTypeEnum.Line, color, byTime, byY, draw);
    /// <summary>
    /// 返回两对象间连线绘图
    /// </summary>
    /// <param name = "sa"></param>
    /// <param name = "ownerObj">起始源</param>
    /// <param name = "targetObj">目标源</param>
    /// <param name = "delay">延时</param>
    /// <param name = "destroy">消失时间</param>
    /// <param name = "name">绘图名字</param>
    /// <param name = "width">线宽</param>
    /// <param name = "color">使用颜色</param>
    /// <param name = "draw">是否直接绘制</param>
    /// <returns></returns>
    public static DrawPropertiesEdit DrawConnection(this ScriptAccessory sa, object ownerObj, object targetObj, int delay, int destroy, string name, Vector4 color, float width = 1f, bool draw = true) => sa.DrawOwnerBase(ownerObj, targetObj, delay, destroy, name, 0, 0, width, width, 0, 0, DrawModeEnum.Imgui, DrawTypeEnum.Line, color, false, true, draw);
    public static DrawPropertiesEdit Create(ScriptAccessory accessory, string name = null, Vector2? scale = null, Vector4? color = null, long? duration = null, long? delay = null, ulong? owner = null, Vector3? position = null, ulong? targetObject = null, Vector3? targetPosition = null, float? rotation = null, float? radian = null, Vector2? innerScale = null, ScaleMode? scaleMode = null)
    {
        var dp = accessory.Data.GetDefaultDrawProperties();
        if (name != null)
            dp.Name = name;
        if (scale.HasValue)
            dp.Scale = scale.Value;
        if (color.HasValue)
            dp.Color = color.Value;
        if (duration.HasValue)
            dp.DestoryAt = duration.Value;
        if (delay.HasValue)
            dp.Delay = delay.Value;
        if (owner.HasValue)
            dp.Owner = owner.Value;
        if (position.HasValue)
            dp.Position = position.Value;
        if (targetObject.HasValue)
            dp.TargetObject = targetObject.Value;
        if (targetPosition.HasValue)
            dp.TargetPosition = targetPosition.Value;
        if (rotation.HasValue)
            dp.Rotation = rotation.Value;
        if (radian.HasValue)
            dp.Radian = radian.Value;
        if (innerScale.HasValue)
            dp.InnerScale = innerScale.Value;
        if (scaleMode.HasValue)
            dp.ScaleMode = scaleMode.Value;
        return dp;
    }

    public static void Send(ScriptAccessory accessory, DrawModeEnum mode, DrawTypeEnum type, DrawPropertiesEdit properties, DrawCallbackDelegate callback = null, bool preserveColor = false)
    {
        if (!ScriptRuntime.IsCurrent(accessory))
            return;
        if (type == DrawTypeEnum.Displacement && !preserveColor)
            properties.Color = DancingMadIntegrated.UnifiedGuidanceColor;
        if (callback == null)
            accessory.Method.SendDraw(mode, type, properties);
        else
            accessory.Method.SendDraw(mode, type, properties, callback);
    }

    public static DrawPropertiesEdit WaypointDp(this ScriptAccessory sa, Vector3 target, uint duration, uint delay = 0, string name = "Waypoint", Vector4? color = null)
    {
        var dp = DrawTools.Create(sa, name: name, color: color ?? sa.Data.DefaultSafeColor, owner: sa.Data.Me, targetPosition: target, duration: duration, delay: delay, scale: new Vector2(2), scaleMode: ScaleMode.YByDistance);
        return dp;
    }
}

internal static class MarkerHelper
{
    public static void MarkPlayerByIdx(this ScriptAccessory sa, int idx, MarkType marker, bool enable = true, bool local = false, bool localString = false)
    {
        if (!enable)
            return;
        if (localString)
            sa.Log.Debug($"[本地字符模拟] 为{idx}({sa.GetPlayerJobByIndex(idx)})标上{marker}。");
        else
            sa.Method.Mark(sa.Data.PartyList[idx], marker, local);
    }
}

internal static class DebugFunction
{
    private static readonly List<string> PrefixWhiteList = [""];
    private static readonly List<string> PrefixBlackList = [""];
    public static void DebugMsg(this ScriptAccessory sa, string msg, [CallerMemberName] string prefix = "", bool showInChatBox = true, bool enableWhiteList = false, bool enableBlackList = true)
    {
        if (!DancingMadIntegrated.P3Guide_Debugging)
            return;
        if (enableWhiteList)
            if (!PrefixWhiteList.Contains(prefix))
                return;
        if (enableBlackList)
            if (PrefixBlackList.Contains(prefix))
                return;
        sa.Log.Debug($"[{prefix}] {msg}");
        if (!showInChatBox)
            return;
        sa.Method.SendChat($"/e [{prefix}] {msg}");
    }
}

internal static class SpecialFunction
{
    public static unsafe void WriteVisible(this ScriptAccessory sa, IGameObject? actor, bool visible)
    {
        const VisibilityFlags VISIBLE_FLAG = VisibilityFlags.None;
        const VisibilityFlags INVISIBILITY_FLAG = VisibilityFlags.Model;
        try
        {
            var flagsPtr = &((GameObject*)actor?.Address)->RenderFlags;
            *flagsPtr = visible ? VISIBLE_FLAG : INVISIBILITY_FLAG;
        }
        catch (Exception e)
        {
            sa.Log.Error(e.ToString());
            throw;
        }
    }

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
                if (obj.IsDead || obj.IsTargetable)
                    return;
                charaStruct->TargetableStatus |= ObjectTargetableFlags.IsTargetable;
            }
            else
            {
                if (!obj.IsTargetable)
                    return;
                charaStruct->TargetableStatus &= ~ObjectTargetableFlags.IsTargetable;
            }
        }

        sa.Log.Debug($"SetTargetable {targetable} => {obj.Name} {obj}");
    }

    public static unsafe void AlphaModify(this ScriptAccessory sa, IGameObject? obj, float alpha, Func<float, bool>? shouldModify = null)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        sa.Method.RunOnMainThreadAsync(Action);
        void Action()
        {
            if (obj == null)
                return;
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

            if (shouldModify != null && !shouldModify(charaStruct->Alpha))
                return;
            charaStruct->Alpha = alpha;
        // charaStruct->DisableDraw();
        // charaStruct->EnableDraw();
        // sa.Log.Debug($"AlphaModify => {obj.Name.TextValue} | {obj} => {alpha}");
        }
    }
}

/// <summary>统一管理延迟和后台任务；重置、转阶段及卸载时取消旧任务。</summary>
internal sealed class ScriptRuntime
{
    private static readonly ConditionalWeakTable<ScriptAccessory, ScriptRuntime> Instances = new();
    private static readonly AsyncLocal<Scope> Current = new();
    private static readonly Action<ScriptAccessory.MethodAccessory, int, Action> ReplayDelay = FindReplayDelay();
    private readonly object _gate = new();
    private Generation _generation = new();
    private int _active;
    private Action _whenIdle;
    private sealed class Generation
    {
        internal readonly CancellationTokenSource Source = new();
        internal int Active;
        internal bool Retired;
    }

    internal sealed class Scope : IDisposable
    {
        private readonly ScriptRuntime _runtime;
        internal ScriptRuntime Runtime => _runtime;
        private readonly Generation _generation;
        private readonly Scope _previous;
        private bool _disposed;
        internal CancellationToken Token => _generation.Source.Token;
        internal bool IsCurrent => !_generation.Source.IsCancellationRequested;

        private Scope(ScriptRuntime runtime, Generation generation)
        {
            _runtime = runtime;
            _generation = generation;
            _previous = Current.Value;
            Current.Value = this;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Current.Value = _previous;
            Action cleanup = null;
            lock (_runtime._gate)
            {
                _generation.Active--;
                _runtime._active--;
                if (_generation.Retired && _generation.Active == 0)
                    _generation.Source.Dispose();
                if (_runtime._active == 0)
                {
                    cleanup = _runtime._whenIdle;
                    _runtime._whenIdle = null;
                }
            }

            cleanup?.Invoke();
        }

        internal static Scope Create(ScriptRuntime runtime)
        {
            lock (runtime._gate)
            {
                var generation = runtime._generation;
                generation.Active++;
                runtime._active++;
                return new Scope(runtime, generation);
            }
        }

        internal static Scope Create(ScriptRuntime runtime, Scope parent)
        {
            lock (runtime._gate)
            {
                var generation = parent._generation;
                if (!ReferenceEquals(runtime._generation, generation) || generation.Source.IsCancellationRequested)
                    return null;
                generation.Active++;
                runtime._active++;
                return new Scope(runtime, generation);
            }
        }
    }

    private static ScriptRuntime For(ScriptAccessory accessory) => Instances.GetValue(accessory, _ => new());
    internal static Scope Enter(ScriptAccessory accessory) => Scope.Create(For(accessory));
    internal static bool IsCurrent(ScriptAccessory accessory) => Current.Value?.IsCurrent ?? !For(accessory)._generation.Source.IsCancellationRequested;
    internal static void Reset(ScriptAccessory accessory) => For(accessory).Replace(false);
    internal static void Stop(ScriptAccessory accessory) => For(accessory).Replace(true);
    private void Replace(bool stopped)
    {
        lock (_gate)
        {
            var old = _generation;
            _generation = new Generation();
            if (stopped)
                _generation.Source.Cancel();
            old.Source.Cancel();
            old.Retired = true;
            if (old.Active == 0)
                old.Source.Dispose();
        }
    }

    internal static void WhenIdle(ScriptAccessory accessory, Action cleanup)
    {
        var runtime = For(accessory);
        lock (runtime._gate)
        {
            if (runtime._active != 0)
            {
                runtime._whenIdle += cleanup;
                return;
            }
        }

        cleanup();
    }

    internal static Task Run(ScriptAccessory accessory, Func<Task> action)
    {
        // 在排队时捕获当前代际，避免排队期间重置后误用新一轮状态。
        var previous = Current.Value;
        var runtime = For(accessory);
        var scope = previous != null && ReferenceEquals(previous.Runtime, runtime)
            ? Scope.Create(runtime, previous)
            : Enter(accessory);
        if (scope == null) return Task.CompletedTask;
        Current.Value = previous;
        return Task.Run(async () =>
        {
            Current.Value = scope;
            try
            {
                scope.Token.ThrowIfCancellationRequested();
                await action();
            }
            catch (OperationCanceledException)when (!scope.IsCurrent)
            {
            }
            catch (Exception ex)
            {
                accessory.Log.Error($"[整合脚本后台任务] {ex}");
            }
            finally
            {
                scope.Dispose();
            }
        });
    }

    // 原 async void 事件在第一个 await 前同步执行，保留该执行顺序。
    internal static async Task RunInline(ScriptAccessory accessory, Func<Task> action)
    {
        var previous = Current.Value;
        var runtime = For(accessory);
        var scope = previous != null && ReferenceEquals(previous.Runtime, runtime)
            ? Scope.Create(runtime, previous)
            : Enter(accessory);
        if (scope == null)
            return;
        try
        {
            scope.Token.ThrowIfCancellationRequested();
            await action();
        }
        catch (OperationCanceledException) when (!scope.IsCurrent)
        {
        }
        catch (Exception ex)
        {
            accessory.Log.Error($"[整合脚本异步事件] {ex}");
        }
        finally
        {
            scope.Dispose();
        }
    }

    internal static Task Run(ScriptAccessory accessory, Action action) => Run(accessory, () =>
    {
        action();
        return Task.CompletedTask;
    });
    internal static Task Schedule(ScriptAccessory accessory, int milliseconds, Action action) => Run(accessory, async () =>
    {
        await Delay(accessory, milliseconds);
        action();
    });
    internal static async Task Delay(ScriptAccessory accessory, int milliseconds)
    {
        var token = Current.Value?.Token ?? For(accessory)._generation.Source.Token;
        token.ThrowIfCancellationRequested();
        if (ReplayDelay == null)
        {
            await Task.Delay(milliseconds, token);
            return;
        }

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => completion.TrySetCanceled(token));
        ReplayDelay(accessory.Method, milliseconds, () => completion.TrySetResult(true));
        await completion.Task;
    }

    internal static bool Wait(ScriptAccessory accessory, WaitHandle signal, int milliseconds)
    {
        var token = Current.Value?.Token ?? For(accessory)._generation.Source.Token;
        return WaitHandle.WaitAny(new[] { signal, token.WaitHandle }, milliseconds) == 0 && !token.IsCancellationRequested;
    }

    private static Action<ScriptAccessory.MethodAccessory, int, Action> FindReplayDelay()
    {
        // 新版优先使用跟随录像的 RunDelayed；旧版插件仍可直接编译和使用。
        var method = typeof(ScriptAccessory.MethodAccessory).GetMethod("RunDelayed", new[] { typeof(int), typeof(Action) });
        if (method == null)
            return null;
        return method.CreateDelegate<Action<ScriptAccessory.MethodAccessory, int, Action>>();
    }
}
#endregion 共用解析、绘图与P3状态工具
