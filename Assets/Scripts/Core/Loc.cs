using System;
using System.Collections.Generic;
using UnityEngine;

public enum Lang { RU = 0, EN = 1, KK = 2 }

/// Локализация: русский, английский, казахский. Язык хранится в PlayerPrefs ("SM_Lang").
/// Использование: Loc.T("menu.new"), Loc.F("wave.title", 2), Loc.Unit(def).
public static class Loc
{
    public static readonly string[] LangNames = { "Русский", "English", "Қазақша" };
    public static event Action Changed;

    static Lang? current;
    public static Lang Current
    {
        get
        {
            if (current == null)
            {
                int saved = PlayerPrefs.GetInt("SM_Lang", -1);
                current = saved >= 0 ? (Lang)saved : DetectSystem();
            }
            return current.Value;
        }
        set
        {
            if (current == value) return;
            current = value;
            PlayerPrefs.SetInt("SM_Lang", (int)value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }

    static Lang DetectSystem() => Application.systemLanguage switch
    {
        SystemLanguage.Russian or SystemLanguage.Ukrainian or SystemLanguage.Belarusian => Lang.RU,
        _ => Application.systemLanguage.ToString() == "Kazakh" ? Lang.KK : Lang.EN,
    };

    public static string T(string key)
    {
        if (Table.TryGetValue(key, out var v)) return v[(int)Current] ?? v[0];
        return key;
    }

    public static string F(string key, params object[] args)
    {
        try { return string.Format(T(key), args); }
        catch (FormatException) { return T(key); }
    }

    /// Имя юнита на текущем языке (ключ — имя ассета UnitDef), иначе displayName.
    public static string Unit(UnitDef d)
    {
        if (!d) return "";
        return Table.TryGetValue("unit." + d.name, out var v) ? v[(int)Current] ?? v[0] : d.displayName;
    }

    public static string Dungeon(int index) => T("dng." + index);

    // ключ → { RU, EN, KK }
    static readonly Dictionary<string, string[]> Table = new()
    {
        // ---------- главное меню ----------
        ["menu.new"] = new[] { "НОВАЯ ИГРА", "NEW GAME", "ЖАҢА ОЙЫН" },
        ["menu.continue"] = new[] { "ПРОДОЛЖИТЬ", "CONTINUE", "ЖАЛҒАСТЫРУ" },
        ["menu.dungeons"] = new[] { "ПОДЗЕМЕЛЬЯ", "DUNGEONS", "ЗЫНДАНДАР" },
        ["menu.settings"] = new[] { "НАСТРОЙКИ", "SETTINGS", "БАПТАУЛАР" },
        ["menu.quit"] = new[] { "ВЫХОД", "QUIT", "ШЫҒУ" },
        ["menu.select"] = new[] { "ВЫБОР ПОДЗЕМЕЛЬЯ", "SELECT DUNGEON", "ЗЫНДАН ТАҢДАУ" },
        ["menu.locked"] = new[] { "(закрыто)", "(locked)", "(жабық)" },
        ["menu.back"] = new[] { "НАЗАД", "BACK", "АРТҚА" },
        ["set.volume"] = new[] { "Громкость", "Volume", "Дыбыс" },
        ["set.sens"] = new[] { "Чувствительность", "Sensitivity", "Сезімталдық" },
        ["set.lang"] = new[] { "Язык", "Language", "Тіл" },
        ["set.touch"] = new[] { "Сенсорное управление", "Touch controls", "Сенсорлы басқару" },
        ["set.on"] = new[] { "ВКЛ", "ON", "ҚОСУЛЫ" },
        ["set.off"] = new[] { "ВЫКЛ", "OFF", "ӨШІРУЛІ" },
        ["set.auto"] = new[] { "АВТО", "AUTO", "АВТО" },
        ["set.fps"] = new[] { "Показывать FPS", "Show FPS", "FPS көрсету" },
        ["set.pool"] = new[] { "Пул", "Pool", "Пул" },

        // ---------- подземелья ----------
        ["dng.0"] = new[] { "Руины Небесных Врат", "Ruins of the Heavenly Gate", "Аспан Қақпасының Қирандылары" },
        ["dng.1"] = new[] { "Тронный Зал Демонов", "Demon Throne Hall", "Жындар Тақ Залы" },
        ["dng.2"] = new[] { "Адская Цитадель", "Infernal Citadel", "Тозақ Қамалы" },
        ["dng.sub"] = new[] { "Подземелье {0} из 3", "Dungeon {0} of 3", "Зындан {0} / 3" },

        // ---------- HUD ----------
        ["hud.monarch"] = new[] { "МОНАРХ ТЕНЕЙ", "SHADOW MONARCH", "КӨЛЕҢКЕЛЕР ӘМІРШІСІ" },
        ["hud.burst"] = new[] { "[Q] Взрыв", "[Q] Burst", "[Q] Жарылыс" },
        ["hud.flurry"] = new[] { "[I] Шквал", "[I] Flurry", "[I] Дауыл" },
        ["hud.dash"] = new[] { "[ПРОБЕЛ] Рывок", "[SPACE] Dash", "[БОС ОРЫН] Серпу" },
        ["hud.fireball"] = new[] { "[F] Огн. шар", "[F] Fireball", "[F] От шары" },
        ["hud.fireball_locked"] = new[] { "Огн. шар: убейте 1-го босса", "Fireball: defeat boss 1", "От шары: 1-боссты жеңіңіз" },
        ["hud.arise_hint"] = new[] { "нажмите [E]", "press [E]", "[E] басыңыз" },
        ["touch.attack"] = new[] { "УДАР", "HIT", "СОҚҚЫ" },
        ["hud.arise_hint_touch"] = new[] { "нажмите кнопку", "tap the button", "батырманы басыңыз" },
        ["hud.help"] = new[]
        {
            "WASD — движение   Shift — бег   Пробел — рывок\nЛКМ — атака (комбо x3)   I — шквал   Q/ПКМ — взрыв тени\nF — огненный шар   E — ARISE   1-3 — призыв тени   R — все тени\nEsc — пауза",
            "WASD — move   Shift — sprint   Space — dash\nLMB — attack (combo x3)   I — flurry   Q/RMB — shadow burst\nF — fireball   E — ARISE   1-3 — summon shadow   R — all shadows\nEsc — pause",
            "WASD — қозғалыс   Shift — жүгіру   Бос орын — серпу\nТСБ — шабуыл (комбо x3)   I — дауыл   Q/ОСБ — көлеңке жарылысы\nF — от шары   E — ARISE   1-3 — көлеңке шақыру   R — барлық көлеңке\nEsc — үзіліс",
        },
        ["hud.slot_fight"] = new[] { "В бою", "Fighting", "Шайқаста" },
        ["hud.slot_ready"] = new[] { "Готова [{0}]", "Ready [{0}]", "Дайын [{0}]" },
        ["hud.slot_cd"] = new[] { "Перезарядка {0:0.0}", "Cooldown {0:0.0}", "Қайта жүктеу {0:0.0}" },
        ["pause.title"] = new[] { "ПАУЗА", "PAUSED", "ҮЗІЛІС" },
        ["pause.resume"] = new[] { "Продолжить", "Resume", "Жалғастыру" },
        ["pause.restart"] = new[] { "Начать заново", "Restart", "Қайта бастау" },
        ["pause.menu"] = new[] { "Главное меню", "Main menu", "Басты мәзір" },
        ["defeat.title"] = new[] { "ВЫ ПАЛИ", "YOU HAVE FALLEN", "СІЗ ҚАЗА ТАПТЫҢЫЗ" },
        ["defeat.retry"] = new[] { "Попробовать снова", "Try again", "Қайта көру" },
        ["defeat.revive"] = new[] { "▶ Воскреснуть (реклама)", "▶ Revive (watch ad)", "▶ Тірілу (жарнама)" },
        ["defeat.revive_used"] = new[] { "Воскрешение уже использовано", "Revive already used", "Тірілу қолданылды" },
        ["ad.loading"] = new[] { "Загрузка рекламы...", "Loading ad...", "Жарнама жүктелуде..." },
        ["ad.failed"] = new[] { "Реклама недоступна, попробуйте позже", "Ad not available, try later", "Жарнама қолжетімсіз, кейінірек көріңіз" },
        ["ad.sim_title"] = new[] { "РЕКЛАМА", "ADVERTISEMENT", "ЖАРНАМА" },
        ["ad.sim_body"] = new[] { "Тестовая реклама с наградой\nНаграда через {0} c", "Test rewarded ad\nReward in {0} s", "Сыйлықты сынақ жарнама\nСыйлық {0} с кейін" },
        ["revive.title"] = new[] { "ВОСКРЕШЕНИЕ", "REVIVED", "ТІРІЛУ" },
        ["revive.sub"] = new[] { "Монарх восстаёт с полным здоровьем", "The Monarch rises with full health", "Әмірші толық денсаулықпен тұрады" },
        ["final.title"] = new[] { "МОНАРХ ТЕНЕЙ ПРОБУДИЛСЯ", "THE SHADOW MONARCH HAS AWAKENED", "КӨЛЕҢКЕЛЕР ӘМІРШІСІ ОЯНДЫ" },
        ["final.stats"] = new[]
        {
            "Время: {0}:{1:00}    Убито врагов: {2}    Теней в армии: {3}",
            "Time: {0}:{1:00}    Enemies slain: {2}    Shadows in army: {3}",
            "Уақыт: {0}:{1:00}    Жау өлтірілді: {2}    Әскердегі көлеңкелер: {3}",
        },

        // ---------- ход подземелья ----------
        ["obj.advance"] = new[] { "Продвигайтесь вглубь подземелья", "Advance deeper into the dungeon", "Зынданның тереңіне жылжыңыз" },
        ["obj.wave"] = new[] { "Волна {0}/{1} — осталось врагов: {2}", "Wave {0}/{1} — enemies left: {2}", "Толқын {0}/{1} — қалған жау: {2}" },
        ["obj.lair"] = new[] { "Войдите в логово босса", "Enter the boss lair", "Босс апанына кіріңіз" },
        ["obj.boss"] = new[] { "Победите босса", "Defeat the boss", "Боссты жеңіңіз" },
        ["obj.arise"] = new[] { "Извлеките тень босса: подойдите и нажмите [E]", "Extract the boss's shadow: approach and press [E]", "Босс көлеңкесін шығарыңыз: жақындап [E] басыңыз" },
        ["obj.portal"] = new[] { "Войдите в портал, чтобы спуститься глубже", "Enter the portal to descend deeper", "Тереңірек түсу үшін порталға кіріңіз" },
        ["obj.done"] = new[] { "Подземелья покорены", "All dungeons conquered", "Зындандар бағындырылды" },
        ["toast.shadows"] = new[] { "Тени готовы к призыву: клавиши 1-3 или R", "Shadows ready: keys 1-3 or R", "Көлеңкелер дайын: 1-3 немесе R" },
        ["wave.title"] = new[] { "ВОЛНА {0}", "WAVE {0}", "{0}-ТОЛҚЫН" },
        ["wave.sub"] = new[] { "Уничтожьте всех врагов", "Destroy all enemies", "Барлық жауды жойыңыз" },
        ["wave.clear"] = new[] { "ВОЛНА ЗАЧИЩЕНА", "WAVE CLEARED", "ТОЛҚЫН ТАЗАРТЫЛДЫ" },
        ["wave.next"] = new[] { "Двигайтесь дальше", "Move on", "Әрі қарай жүріңіз" },
        ["wave.boss_ahead"] = new[] { "Впереди логово босса...", "The boss lair lies ahead...", "Алда босс апаны..." },
        ["boss.sub"] = new[] { "ВОЛНА 4 — БОСС ПОДЗЕМЕЛЬЯ", "WAVE 4 — DUNGEON BOSS", "4-ТОЛҚЫН — ЗЫНДАН БОССЫ" },
        ["boss.dead"] = new[] { "БОСС ПОВЕРЖЕН", "BOSS DEFEATED", "БОСС ЖЕҢІЛДІ" },
        ["boss.dead_sub"] = new[] { "Подойдите к телу и нажмите [E] — ARISE", "Approach the body and press [E] — ARISE", "Денеге жақындап [E] басыңыз — ARISE" },
        ["boss.rage"] = new[] { "ЯРОСТЬ БОССА", "BOSS ENRAGED", "БОСС ҚАҺАРЫ" },
        ["boss.rage_sub"] = new[] { "{0} призывает слуг!", "{0} summons minions!", "{0} қызметшілерін шақырады!" },
        ["boss.volley"] = new[] { "{0} готовит залп!", "{0} prepares a volley!", "{0} оқ жаудыруға дайындалуда!" },
        ["arise.done"] = new[] { "ТЕНЬ ИЗВЛЕЧЕНА", "SHADOW EXTRACTED", "КӨЛЕҢКЕ ШЫҒАРЫЛДЫ" },
        ["arise.done_sub"] = new[] { "«{0}» теперь служит вам  •  слот {1}", "\"{0}\" now serves you  •  slot {1}", "«{0}» енді сізге қызмет етеді  •  {1}-ұяшық" },
        ["fireball.title"] = new[] { "НОВАЯ СИЛА", "NEW POWER", "ЖАҢА КҮШ" },
        ["fireball.sub"] = new[] { "Огненный шар разблокирован — клавиша [F]", "Fireball unlocked — key [F]", "От шары ашылды — [F] пернесі" },
        ["shadow.executed"] = new[] { "Тень «{0}» казнила врага!", "Shadow \"{0}\" executed an enemy!", "«{0}» көлеңкесі жауды жазалады!" },
        ["shadow.cd"] = new[] { "{0}: перезарядка {1:0} c", "{0}: cooldown {1:0} s", "{0}: қайта жүктеу {1:0} с" },
        ["shadow.fell"] = new[] { "Тень «{0}» пала. Призыв через {1:0} c", "Shadow \"{0}\" has fallen. Summon in {1:0} s", "«{0}» көлеңкесі құлады. {1:0} с кейін шақыру" },

        // ---------- юниты (ключ — имя ассета) ----------
        ["unit.Player"] = new[] { "Монарх Теней", "Shadow Monarch", "Көлеңкелер Әміршісі" },
        ["unit.StoneGhoul"] = new[] { "Каменный упырь", "Stone Ghoul", "Тас жалмауыз" },
        ["unit.RuinSentinel"] = new[] { "Страж руин", "Ruin Sentinel", "Қиранды күзетшісі" },
        ["unit.GatekeeperKnight"] = new[] { "Привратник Бездны", "Gatekeeper of the Abyss", "Тұңғиық Қақпашысы" },
        ["unit.HallImp"] = new[] { "Чертёнок зала", "Hall Imp", "Зал шайтаншасы" },
        ["unit.ChainWarden"] = new[] { "Цепной надзиратель", "Chain Warden", "Шынжырлы бақылаушы" },
        ["unit.EmberCaster"] = new[] { "Огненный заклинатель", "Ember Caster", "Отты дуагер" },
        ["unit.ThroneDemon"] = new[] { "Демон Трона", "Throne Demon", "Тақ Жыны" },
        ["unit.OrcShaman"] = new[] { "Верховный шаман орков", "High Orc Shaman", "Орктардың Бас бақсысы" },
        ["unit.InfernalLegionnaire"] = new[] { "Адский легионер", "Infernal Legionnaire", "Тозақ легионері" },
        ["unit.FlameBrute"] = new[] { "Пламенный громила", "Flame Brute", "Жалынды алпауыт" },
        ["unit.InfernalColossus"] = new[] { "Инфернальный Колосс", "Infernal Colossus", "Тозақ Алыбы" },
    };
}
