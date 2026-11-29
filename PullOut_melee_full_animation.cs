using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using GTA;
using GTA.Native;

// ===========================================================
//  PullOut.cs  -  replaces PYGO.dll (weapon draw animation)
//   - pistols: draw from the waist (same animations as PYGO)
//   - NEW: melee weapons (bat, knife, crowbar ...) also get a draw animation
//   - NEW: green popup at the bottom centre with the weapon picture
//  Settings: scripts\PulloutSettings.ini (same lists as PYGO)
//  Pictures: scripts\PinkUI\weapons\*.png
// ===========================================================
public class PullOut : Script
{
    // ===== draw space 1280x720 =====
    const float DW = 1280f, DH = 720f;
    static float SW { get { return GTA.UI.Screen.ScaledWidth; } }
    static float NX(float x) { return ((SW - DW) / 2f + x) / SW; }

    // ===== settings (PulloutSettings.ini overrides) =====
    bool holsterAnim = true;       // also play an animation when you put the weapon away
    bool popupOn = true;
    float popupSeconds = 2.4f;
    HashSet<uint>[] pistolSets = { new HashSet<uint>(), new HashSet<uint>(), new HashSet<uint>() };
    HashSet<uint> meleeList = new HashSet<uint>();
    const uint UNARMED = 2725352035u;      // WEAPON_UNARMED

    // ===== animations =====
    class Anim
    {
        public string Dict, Clip;
        public int Duration, SelectAt;
        public Anim(string d, string c, int dur, int sel)
        { Dict = d; Clip = c; Duration = dur; SelectAt = sel; }
    }
    // category: 1,2,3 = pistol sets (like PYGO), 5 = melee, 0 = no animation
    static Anim DrawAnim(int cat)
    {
        switch (cat)
        {
            case 1: return new Anim("rcmjosh4", "josh_leadout_cop2", 1100, 500);
            case 2: return new Anim("reaction@intimidation@1h", "intro", 1000, 520);
            case 5: return new Anim("reaction@intimidation@1h", "intro", 1800, 1150);
        }
        return null;
    }
    static Anim HolsterAnim(int cat)
    {
        switch (cat)
        {
            case 1: return new Anim("rcmjosh4", "josh_leadout_cop2", 900, 0);
            case 2: return new Anim("reaction@intimidation@1h", "outro", 900, 0);
            case 3: return new Anim("anim@weapons@pistol@doubleaction_holster", "holster", 800, 0);
            case 5: return new Anim("reaction@intimidation@1h", "outro", 1500, 0);
        }
        return null;
    }

    // ===== state =====
    uint lastHash;
    int lastCat;
    int state;               // 0 idle, 1 loading anim, 2 drawing, 3 holster anim
    Anim cur;
    int tStart, tPlay;
    uint targetHash;
    bool selected;
    bool started;

    // popup
    int popStart = -1;
    string popName = "", popIcon = "pistol", popAmmo = "";

    public PullOut()
    {
        LoadSettings();
        Tick += OnTick;
    }

    // ---------- settings ----------
    static uint H(string name) { return (uint)Game.GenerateHash(name.Trim()); }

    void LoadSettings()
    {
        // defaults (same weapons as the PYGO ini)
        string[] s1 = { "WEAPON_PISTOL", "WEAPON_COMBATPISTOL", "WEAPON_MARKSMANPISTOL", "WEAPON_PISTOL_MK2" };
        string[] s2 = { "WEAPON_APPISTOL", "WEAPON_MACHINEPISTOL", "WEAPON_VINTAGEPISTOL" };
        string[] s3 = { "WEAPON_HEAVYPISTOL", "WEAPON_REVOLVER", "WEAPON_STUNGUN" };
        foreach (string n in s1) pistolSets[0].Add(H(n));
        foreach (string n in s2) pistolSets[1].Add(H(n));
        foreach (string n in s3) pistolSets[2].Add(H(n));

        try
        {
            string path = null;
            string[] tries = { "scripts\\PulloutSettings.ini", "scripts/PulloutSettings.ini", "PulloutSettings.ini" };
            foreach (string t in tries) if (File.Exists(t)) { path = t; break; }
            if (path == null) return;

            bool first = true;
            string section = "";
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[')
                {
                    section = line.Trim('[', ']').Trim().ToUpperInvariant();
                    // the first time a weapon list is in the file, replace the default
                    if (first && (section == "WEAPONS_PISTOLS" || section == "WEAPONS_PISTOLS_2" || section == "WEAPONS_PISTOLS_3"))
                    {
                        first = false;
                        foreach (HashSet<uint> hs in pistolSets) hs.Clear();
                    }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (val.Length == 0) continue;

                if (section == "WEAPONS_PISTOLS") pistolSets[0].Add(H(val));
                else if (section == "WEAPONS_PISTOLS_2") pistolSets[1].Add(H(val));
                else if (section == "WEAPONS_PISTOLS_3") pistolSets[2].Add(H(val));
                else if (section == "WEAPONS_MELEE") meleeList.Add(H(val));
                else if (section == "SETTINGS")
                {
                    bool b = val == "1" || val.ToLowerInvariant() == "true";
                    if (key == "HOLSTER") holsterAnim = b;
                    else if (key == "POPUP") popupOn = b;
                    else if (key == "POPUP_SECONDS")
                    {
                        float f;
                        if (float.TryParse(val, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out f) && f > 0.5f)
                            popupSeconds = f;
                    }
                }
            }
        }
        catch (Exception) { }
    }

    // ---------- what kind of weapon ----------
    int Classify(Ped p, uint h)
    {
        for (int i = 0; i < 3; i++)
            if (pistolSets[i].Contains(h)) return i + 1;
        if (meleeList.Contains(h)) return 5;
        WeaponGroup g = p.Weapons.Current.Group;
        if (g == WeaponGroup.Melee) return 5;
        if (g == WeaponGroup.Pistol || g == WeaponGroup.Stungun) return 2;
        return 0;                    // rifles etc: no animation
    }

    static string WeaponEnumName(uint h)
    {
        string n = Enum.GetName(typeof(WeaponHash), (WeaponHash)h);
        return n ?? "";
    }

    static string Pretty(string n)
    {
        if (n.Length == 0) return "Weapon";
        n = Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ");
        n = Regex.Replace(n, "(?<=[A-Z])(?=[A-Z][a-z])", " ");
        return n;
    }

    static string IconFor(string name, int cat)
    {
        string n = name.ToLowerInvariant();
        if (n.Length > 0)
        {
            if (n.Contains("stungun")) return "taser";
            if (n.Contains("revolver")) return "revolver";
            if (n.Contains("machinepistol") || n.Contains("smg") || n.Contains("pdw")) return "smg";
            if (n.Contains("sniper") || n.Contains("marksmanrifle")) return "sniper";
            if (n.Contains("shotgun") || n.Contains("sawnoff")) return "shotgun";
            if (n.Contains("pistol")) return "pistol";
            if (n.Contains("rifle") || n.Contains("carbine") || n.Contains("bullpup") || n == "mg" || n.Contains("gusenberg")) return "rifle";
            if (n.Contains("knife") || n.Contains("dagger") || n.Contains("switchblade")) return "knife";
            if (n.Contains("machete") || n.Contains("hatchet") || n.Contains("battleaxe")) return "machete";
            if (n == "bat" || n.Contains("golfclub") || n.Contains("poolcue")) return "bat";
            if (n.Contains("crowbar") || n.Contains("wrench")) return "crowbar";
            if (n.Contains("hammer")) return "hammer";
            if (n.Contains("nightstick") || n.Contains("flashlight") || n.Contains("knuckle")) return "stick";
            if (n.Contains("grenade") || n.Contains("molotov") || n.Contains("stickybomb") || n.Contains("bzgas")) return "grenade";
        }
        if (cat == 5) return "crowbar";
        if (cat == 0) return "rifle";
        return "pistol";
    }

    // ---------- animation helpers ----------
    static void Request(string dict)
    {
        Function.Call(Hash.REQUEST_ANIM_DICT, dict);
    }
    static bool Loaded(string dict)
    {
        return Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict);
    }

    static void BlockAttack()
    {
        int[] ids = { 24, 25, 257, 140, 141, 142, 263, 264 };
        foreach (int id in ids)
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, id, true);
    }

    // ===========================================================
    void OnTick(object sender, EventArgs e)
    {
        Ped p = Game.Player.Character;
        if (p == null || !p.Exists()) return;
        int now = Game.GameTime;

        if (p.IsDead || DeathScreen.Downed)
        {
            state = 0;
            popStart = -1;
            return;
        }

        DrawPopup(now);

        if (state != 0)
        {
            Process(p, now);
            return;
        }

        uint h = (uint)p.Weapons.Current.Hash;
        if (h != lastHash)
        {
            OnChange(p, h, now);
            if (state == 0) { lastHash = h; }
        }
    }

    void OnChange(Ped p, uint h, int now)
    {
        bool ok = p.IsOnFoot && !p.IsInVehicle() && !p.IsInCover;

        if (h != UNARMED)
        {
            int cat = Classify(p, h);
            ShowPopup(p, h, cat, now);
            Anim a = DrawAnim(cat);
            lastCat = cat;
            if (ok && a != null)
            {
                targetHash = h;
                p.Weapons.Select(WeaponHash.Unarmed);   // hidden until the hand is at the waist
                cur = a;
                Request(a.Dict);
                tStart = now;
                selected = false;
                started = false;
                state = 1;
            }
        }
        else if (lastHash != UNARMED && holsterAnim && ok)
        {
            Anim a = HolsterAnim(lastCat);
            if (a != null)
            {
                cur = a;
                Request(a.Dict);
                tStart = now;
                started = false;
                state = 3;
            }
        }
    }

    void Process(Ped p, int now)
    {
        // stop if something else takes over
        if (p.IsInVehicle() || p.IsInCover)
        {
            if (state == 1 || state == 2) p.Weapons.Select((WeaponHash)targetHash);
            lastHash = (uint)p.Weapons.Current.Hash;
            state = 0;
            return;
        }

        if (state == 1 || state == 3)
        {
            if (!started)
            {
                if (Loaded(cur.Dict))
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, p, cur.Dict, cur.Clip,
                        8f, -8f, cur.Duration, 48, 0f, false, false, false);
                    tPlay = now;
                    started = true;
                    if (state == 1) state = 2;
                }
                else if (now - tStart > 1500)
                {
                    // animation not available: just equip
                    if (state == 1) p.Weapons.Select((WeaponHash)targetHash);
                    lastHash = (uint)p.Weapons.Current.Hash;
                    state = 0;
                }
                if (state == 1) BlockAttack();
                return;
            }
        }

        if (state == 2)
        {
            BlockAttack();
            if (!selected && now - tPlay >= cur.SelectAt)
            {
                p.Weapons.Select((WeaponHash)targetHash);
                selected = true;
            }
            if (now - tPlay >= cur.Duration)
            {
                if (!selected) p.Weapons.Select((WeaponHash)targetHash);
                lastHash = (uint)p.Weapons.Current.Hash;
                state = 0;
            }
        }
        else if (state == 3)
        {
            if (now - tPlay >= cur.Duration)
            {
                lastHash = (uint)p.Weapons.Current.Hash;
                state = 0;
            }
        }
    }

    // ---------- popup ----------
    void ShowPopup(Ped p, uint h, int cat, int now)
    {
        if (!popupOn) return;
        string en = WeaponEnumName(h);
        popName = Pretty(en);
        popIcon = IconFor(en, cat);
        try
        {
            Weapon w = p.Weapons.Current;
            popAmmo = cat == 5 ? "MELEE" : "AMMO " + w.AmmoInClip + " / " + w.Ammo;
        }
        catch (Exception) { popAmmo = ""; }
        popStart = now;
    }

    void DrawPopup(int now)
    {
        if (popStart < 0) return;
        float total = popupSeconds * 1000f;
        float el = now - popStart;
        if (el > total) { popStart = -1; return; }

        // slide up when it appears, slide down when it leaves
        float off = 0f;
        if (el < 220f) { float t = el / 220f; off = 46f * (1f - t * (2f - t)); }
        else if (el > total - 260f) { float t = (el - (total - 260f)) / 260f; off = 46f * t * t; }

        float x = 640f - 110f, y = 626f + off;
        Panel("po_panel.png", x, y, 220f, 66f, 6f,
            new float[][] { new float[] { 94f, 7f, 118f, 52f } });
        Spr("wi_" + popIcon + ".png", x + 8f, y + 14f, 80f, 40f);

        PT("EQUIPPED", x + 100f, y + 8f, 0.22f, 80, 235, 100, 0);
        PT(popName, x + 100f, y + 19f, popName.Length > 13 ? 0.34f : 0.4f, 255, 255, 255, 0);
        if (popAmmo.Length > 0)
            PT(popAmmo, x + 100f, y + 42f, 0.24f, 160, 255, 175, 0);
    }

    // ---------- drawing helpers ----------
    Dictionary<string, GTA.UI.CustomSprite> sprs = new Dictionary<string, GTA.UI.CustomSprite>();
    Dictionary<string, string> found = new Dictionary<string, string>();
    bool sprOff;
    static readonly string[] Dirs = {
        "scripts\\PinkUI\\weapons\\", "scripts/PinkUI/weapons/",
        "scripts\\PinkUI\\", "scripts/PinkUI/"
    };

    string Find(string name)
    {
        string p;
        if (found.TryGetValue(name, out p)) return p;
        foreach (string d in Dirs)
        {
            try { if (File.Exists(d + name)) { found[name] = d + name; return d + name; } }
            catch (Exception) { }
        }
        found[name] = null;
        return null;
    }

    bool Spr(string name, float x, float y, float w, float h)
    {
        if (sprOff) return false;
        try
        {
            string path = Find(name);
            if (path == null) return false;
            GTA.UI.CustomSprite s;
            if (!sprs.TryGetValue(path, out s))
            {
                s = new GTA.UI.CustomSprite(path,
                    new System.Drawing.SizeF(w, h), new System.Drawing.PointF(0f, 0f));
                sprs[path] = s;
            }
            s.Size = new System.Drawing.SizeF(w * DW / SW, h);
            s.Position = new System.Drawing.PointF(NX(x) * DW, y);
            s.Draw();
            return true;
        }
        catch (Exception) { sprOff = true; return false; }
    }

    static void PR(float x, float y, float w, float h, int r, int g, int b, int a)
    {
        Function.Call(Hash.DRAW_RECT, NX(x + w / 2f), (y + h / 2f) / DH,
            w / SW, h / DH, r, g, b, a);
    }

    static void PT(string s, float x, float y, float scale, int r, int g, int b, int align)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, 255);
        Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, NX(x), y / DH, 0);
    }

    // panel PNG has a transparent window for the text; its dark fill is drawn here
    void Panel(string spr, float x, float y, float w, float h, float m, float[][] holes)
    {
        foreach (float[] hl in holes)
            PR(x + hl[0], y + hl[1], hl[2], hl[3], 8, 12, 10, 255);
        if (!Spr(spr, x - m, y - m, w + 2f * m, h + 2f * m))
        {
            PR(x - 1.5f, y - 1.5f, w + 3f, h + 3f, 50, 230, 70, 255);
            PR(x, y, w, h, 8, 12, 10, 255);
        }
    }
}
