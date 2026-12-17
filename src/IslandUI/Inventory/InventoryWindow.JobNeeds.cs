using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using IslandUI.UI;
using UnityEngine;

namespace IslandUI
{
    // WHAT A JOB NEEDS, COUNTED WHERE THEY WORK (the rich job tips, step 2). The job
    // card's Needs rows are ticked against the buildings the game's own work
    // code would find for this person, and while a job is hovered (a row of the
    // open Job list, or the closed field) those buildings are pinned in the
    // world with Set place's pins (FeelingArcs): in reach solid with a strand
    // from their place, just out of reach faded with how far it is.
    //
    // THE GAME'S RULE, and where this is an approximation:
    //  - Every job but Cleaning and Repair (NPCMove.Live -> NPCManager.
    //    FindWorkPlace): the nearest WorkPlace of the job's WorkType within 10 m
    //    of where they STAND, any owner. They wander up to their territory
    //    radius around their place (TravelMove), so a building counts as in
    //    their area within territoryRad + 10 m of the place. A building past
    //    10 m from the place is found only while they have wandered toward it.
    //    3D distance, so a house's interior 25 m under it is not near.
    //  - The harvest box is the one factory_harvest_01 and is also searched
    //    across the ground (findZeroHeight): flat distance. Farm stores into it
    //    from the planter, and the pen (farm_breed_01) from the pen - counted
    //    here from the place, not from each planter or pen.
    //  - Livestock: any Breed workplace is work - the pig farm, the pen or the
    //    milker. The pen also needs a harvest box; the milker counts only while
    //    someone in it is hungry or thirsty (WorkPlaceAvailable), not checked.
    //  - Cleaning (TryFindCleaningWork): bodies within 10 m of them; the trash
    //    can and the harvest box are the nearest on the same stage, scene and
    //    house as the body, AT ANY DISTANCE (FindCleaningContainer). Counted on
    //    their own stage and house: there is no out of reach for those.
    //  - Not counted: a building whose slots are all taken right now, or that a
    //    co-op session holds: being busy is not missing.
    internal static partial class InventoryWindow
    {
        private const float JobSearch = 10f;     // FindWorkPlace's and the cleaning search's radius
        private const float OtherSpace = 12f;    // this far above or below you is another space: an interior or the outside over it
        private const float JobPinMargin = 15f;  // out-of-reach pins and counts: this far past the reach
        private const string HarvestBoxKey = "factory_harvest_01";
        private const string MilkerKey = "gen_milk_01";
        private const string PenKey = "farm_breed_01";

        private sealed class NeedSpec
        {
            public string Label;
            public NPCMove.WorkType Type;
            public System.Func<string, bool> Key;   // which item keys of that WorkType; null for any
            public bool Flat;                       // across the ground (the harvest box)
            public bool Stage;                      // Cleaning's: anywhere on their stage and house
            public bool Optional;
            public string[] Icons;                  // keys to take a glyph from when none is built
        }

        private struct NeedSpot
        {
            public WorkPlace Place;
            public float Metres;
            public bool InReach;
        }

        private sealed class NeedFound
        {
            public NeedSpec Spec;
            public readonly List<NeedSpot> Spots = new List<NeedSpot>();
            public int Near, Far;
            public float Nearest = float.MaxValue;   // the nearest out of reach
            public TipState State;
            public string Value;
            public Sprite Icon;
        }

        private sealed class JobReading
        {
            public CommonStates Who;
            public NPCMove.WorkType Type;
            public Vector3 Place;
            public float Reach;
            public float At;
            public readonly List<NeedFound> Needs = new List<NeedFound>();
        }

        private static readonly Dictionary<int, JobReading> JobReadings = new Dictionary<int, JobReading>();
        private static int _jobReadingsOf = -1;

        // The Needs of a job, in the card's order. Labels read at use: a
        // language switch reaches them.
        private static NeedSpec[] JobNeedSpecs(NPCMove.WorkType type)
        {
            string harvestBox = Shared.Loc.Get("orders.need.harvest_box", "Harvest box");
            switch (type)
            {
                case NPCMove.WorkType.Food:
                    return new[] { Need(Shared.Loc.Get("orders.need.food_box", "Food box"), type, null, "foodstorage_01", "foodstorage_02") };
                case NPCMove.WorkType.Wood:
                    return new[] { Need(Shared.Loc.Get("orders.need.lumber_yard", "Lumber yard"), type, null, "factory_wood_01") };
                case NPCMove.WorkType.Stone:
                    return new[] { Need(Shared.Loc.Get("orders.need.quarry", "Quarry"), type, null, "factory_stone_01") };
                case NPCMove.WorkType.Harvest:
                    return new[] { HarvestBox(harvestBox, false, false) };
                case NPCMove.WorkType.Planter:
                    return new[]
                    {
                        Need(Shared.Loc.Get("orders.need.planters", "Planters"), type, null, "planter_01", "planter_02", "planter_03"),
                        HarvestBox(harvestBox, false, false),
                    };
                case NPCMove.WorkType.Breed:
                    return new[]
                    {
                        Need(Shared.Loc.Get("orders.need.pig_farm", "Pig farm or pen"), type, k => k != MilkerKey, "factory_breed_01", PenKey),
                        HarvestBox(harvestBox, false, true),
                        OptionalNeed(Need(Shared.Loc.Get("orders.need.milker", "Milker"), type, k => k == MilkerKey, MilkerKey)),
                    };
                case NPCMove.WorkType.Dig:
                    return new[] { Need(Shared.Loc.Get("orders.need.dig_site", "Dig site"), type, null, "factory_dig_01") };
                case NPCMove.WorkType.Training:
                    return new[] { Need(Shared.Loc.Get("orders.need.sandbag", "Sandbag"), type, null, "gen_sandbag_01") };
                case NPCMove.WorkType.Fishing:
                    // the building as the game's build menu names it, where the
                    // game speaks the player's language
                    return new[] { Need(GameItemName("factory_fishing_01") ?? Shared.Loc.Get("orders.need.fishing_pond", "Fishing pond"),
                        type, null, "factory_fishing_01") };
                case NPCMove.WorkType.Cleaning:
                    NeedSpec can = Need(Shared.Loc.Get("orders.need.trash_can", "Trash can"), type, null, "trashbox_01", "trashbox_02", "trashbox_03");
                    can.Stage = true;
                    return new[] { can, HarvestBox(harvestBox, true, true) };
                default:
                    return null;
            }
        }

        private static NeedSpec Need(string label, NPCMove.WorkType type, System.Func<string, bool> key, params string[] icons)
        {
            return new NeedSpec { Label = label, Type = type, Key = key, Icons = icons };
        }

        private static NeedSpec OptionalNeed(NeedSpec spec)
        {
            spec.Optional = true;
            return spec;
        }

        private static NeedSpec HarvestBox(string label, bool stage, bool optional)
        {
            return new NeedSpec
            {
                Label = label, Type = NPCMove.WorkType.Harvest, Key = k => k == HarvestBoxKey,
                Flat = true, Stage = stage, Optional = optional, Icons = new[] { HarvestBoxKey },
            };
        }

        // where they work from: their place, and how far from it the game finds work
        private static bool JobOrigin(CommonStates who, out Vector3 place, out float reach)
        {
            place = Vector3.zero;
            reach = JobSearch;
            NPCMove move = who != null ? who.nMove : null;
            if (move == null)
            {
                return false;
            }
            place = move.territory != Vector3.zero ? move.territory : who.transform.position;
            reach = JobSearch + Mathf.Max(0f, move.territoryRad);
            return true;
        }

        // Every job's reading for this person, kept half a second: the cards
        // are rewritten with the page and the pins drawn every frame.
        private static JobReading ReadJob(CommonStates who, NPCMove.WorkType type)
        {
            if (who == null || _mn == null || _mn.buildMN == null || _mn.buildMN.workPlaceList == null)
            {
                return null;
            }
            int id = who.GetInstanceID();
            if (_jobReadingsOf != id)
            {
                JobReadings.Clear();
                _jobReadingsOf = id;
            }
            float now = Time.unscaledTime;
            if (JobReadings.TryGetValue((int)type, out JobReading read) && now - read.At < 0.5f && read.Who == who)
            {
                return read;
            }
            NeedSpec[] specs = JobNeedSpecs(type);
            if (specs == null || !JobOrigin(who, out Vector3 place, out float reach))
            {
                JobReadings.Remove((int)type);
                return null;
            }
            read = ReadJobFrom(who, type, specs, place, reach, now);
            JobReadings[(int)type] = read;
            return read;
        }

        // one job's needs counted from a place: the worker's own, or the spot Set
        // place is pointing at
        private static JobReading ReadJobFrom(CommonStates who, NPCMove.WorkType type, NeedSpec[] specs,
            Vector3 place, float reach, float now)
        {
            var read = new JobReading { Who = who, Type = type, Place = place, Reach = reach, At = now };
            int stage = -2;
            foreach (NeedSpec spec in specs)
            {
                if (spec.Stage && stage == -2)
                {
                    stage = CleaningStage(who);
                }
                read.Needs.Add(CountNeed(spec, who, place, reach, stage));
            }
            JudgeNeeds(type, read);
            return read;
        }

        private static NeedFound CountNeed(NeedSpec spec, CommonStates who, Vector3 place, float reach, int stage)
        {
            var found = new NeedFound { Spec = spec };
            List<WorkPlace> list = _mn.buildMN.workPlaceList;
            string iconKey = null;
            float iconDist = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                WorkPlace wp = list[i];
                if (wp == null || wp.workType != spec.Type || !wp.gameObject.activeInHierarchy)
                {
                    continue;
                }
                ItemInfo info = wp.GetComponent<ItemInfo>();
                string key = info != null ? info.itemKey : null;
                if (spec.Key != null && (key == null || !spec.Key(key)))
                {
                    continue;
                }
                float d = spec.Flat ? Flat(place, wp.transform.position) : Vector3.Distance(place, wp.transform.position);
                bool inReach;
                if (spec.Stage)
                {
                    // the bins the game would carry a body near them to
                    if (info == null || info.houseID != who.houseID || wp.gameObject.scene != who.gameObject.scene
                        || stage < 0 || WorkPlaceStage(wp) != stage)
                    {
                        continue;
                    }
                    inReach = true;
                }
                else
                {
                    if (d > reach + JobPinMargin)
                    {
                        if (iconKey == null && key != null) { iconKey = key; }   // a glyph from anywhere
                        continue;
                    }
                    inReach = d <= reach;
                }
                found.Spots.Add(new NeedSpot { Place = wp, Metres = d, InReach = inReach });
                if (inReach)
                {
                    found.Near++;
                }
                else
                {
                    found.Far++;
                    found.Nearest = Mathf.Min(found.Nearest, d);
                }
                if (key != null && d < iconDist)
                {
                    iconDist = d;
                    iconKey = key;
                }
            }
            found.Icon = BuildingIcon(iconKey, spec.Icons);
            return found;
        }

        // the row's state and its right-hand words
        private static void JudgeNeeds(NPCMove.WorkType type, JobReading read)
        {
            bool penNear = false, milkerNear = false;
            if (type == NPCMove.WorkType.Breed)
            {
                foreach (NeedSpot s in read.Needs[0].Spots)
                {
                    ItemInfo info = s.InReach ? s.Place.GetComponent<ItemInfo>() : null;
                    penNear |= info != null && info.itemKey == PenKey;
                }
                milkerNear = read.Needs.Count > 2 && read.Needs[2].Near > 0;
            }
            for (int i = 0; i < read.Needs.Count; i++)
            {
                NeedFound n = read.Needs[i];
                bool optional = n.Spec.Optional;
                if (type == NPCMove.WorkType.Breed)
                {
                    // any one of the three is work; the pen also wants the box
                    if (i == 0) { optional = milkerNear; }
                    if (i == 1) { optional = !penNear; }
                }
                if (n.Near > 0)
                {
                    n.State = TipState.Fits;
                    n.Value = n.Spec.Stage
                        ? Shared.Loc.Get("orders.need.here_map", "{0} on this map", n.Near)
                        : Shared.Loc.Get("orders.need.here", "{0} in their area", n.Near);
                }
                else if (n.Far > 0)
                {
                    n.State = optional ? TipState.Optional : TipState.Missing;
                    n.Value = Shared.Loc.Get("orders.need.far", "{0}, out of reach", Meters(n.Nearest));
                }
                else if (optional)
                {
                    n.State = TipState.Optional;
                    n.Value = Shared.Loc.Get("orders.need.optional", "optional");
                }
                else
                {
                    n.State = TipState.Missing;
                    n.Value = n.Spec.Stage
                        ? Shared.Loc.Get("orders.need.none_map", "none on this map")
                        : Shared.Loc.Get("orders.need.none", "none in their area");
                }
            }
        }

        // a building's glyph: its item's icon, from the nearest one built or
        // from the keys the job's buildings are known by
        private static Sprite BuildingIcon(string key, string[] fallback)
        {
            if (_mn == null || _mn.itemMN == null)
            {
                return null;
            }
            Sprite s = ItemSprite(key);
            for (int i = 0; s == null && fallback != null && i < fallback.Length; i++)
            {
                s = ItemSprite(fallback[i]);
            }
            return s;
        }

        private static Sprite ItemSprite(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }
            ItemData item = _mn.itemMN.FindItem(key);
            Sprite s = item != null ? item.itemSprite : null;
            // the fishing pond's "icon" is the game's blank placeholder disc
            return s != null && s.name != "white_circle" ? s : null;
        }

        // ---- the stage, as Cleaning judges it (NPCManager.TryGetCleaningStage, private) ----

        private static MethodInfo _cleaningStage;
        private static bool _cleaningStageTried;

        private static int CleaningStage(Component c)
        {
            if (!_cleaningStageTried)
            {
                _cleaningStageTried = true;
                _cleaningStage = AccessTools.Method(typeof(NPCManager), "TryGetCleaningStage",
                    new[] { typeof(Component), typeof(int).MakeByRefType() });
            }
            if (_cleaningStage == null || _mn == null || _mn.npcMN == null || c == null)
            {
                return -1;
            }
            try
            {
                var args = new object[] { c, -1 };
                return (bool)_cleaningStage.Invoke(_mn.npcMN, args) ? (int)args[1] : -1;
            }
            catch (System.Exception)
            {
                return -1;
            }
        }

        private static int WorkPlaceStage(WorkPlace wp)
        {
            return wp.stageID >= 0 ? wp.stageID : CleaningStage(wp);
        }

        // ---- the card's rows ----

        private static void NeedRows(TipCard card, NPCMove.WorkType type, CommonStates who)
        {
            NeedSpec[] specs = JobNeedSpecs(type);
            if (specs == null)
            {
                return;
            }
            card.Section(Shared.Loc.Get("tip.needs", "Needs"));
            JobReading read = who != null ? ReadJob(who, type) : null;
            for (int i = 0; i < specs.Length; i++)
            {
                NeedFound n = read != null && i < read.Needs.Count ? read.Needs[i] : null;
                if (n == null)
                {
                    card.Row(specs[i].Label, null, BuildingIcon(null, specs[i].Icons));
                    continue;
                }
                card.Row(specs[i].Label, n.Value, n.Icon, n.State);
            }
        }

        // ---- the pins, while a job is hovered ----

        private static KitDropdown _jobDrop;
        private static Plate _jobPlate;
        private static ArcSet _jobArcs;
        private static readonly List<ArcMark> JobMarks = new List<ArcMark>();
        private static readonly Color JobPinTint = ArcSet.Green;

        // the sheet's layout pass names the Job field and whose it is
        private static void NoteJobDrop(KitDropdown drop, Plate plate)
        {
            _jobDrop = drop;
            _jobPlate = plate;
        }

        private static void TickJobPins()
        {
            NPCMove.WorkType type;
            CommonStates who = _jobPlate != null ? _jobPlate.Owner : null;
            if (!HoveredJob(out type) || who == null || PlacingNow || MenuOverMarker())
            {
                if (_jobArcs != null) { _jobArcs.Hide(); }
                return;
            }
            JobReading read = ReadJob(who, type);
            Camera cam = Camera.main;
            if (read == null || cam == null || (_jobArcs = ArcSetFor(_jobArcs, "Job")) == null)
            {
                if (_jobArcs != null) { _jobArcs.Hide(); }
                return;
            }
            JobMarks.Clear();
            if (!AddJobMarks(JobMarks, read))
            {
                _jobArcs.Hide();
                return;
            }
            _jobArcs.Draw(cam, read.Place + Vector3.up * 0.3f, JobMarks, ArcSafe());
        }

        // A JOB'S BUILDINGS AS PINS, added to `marks`: in reach solid, near misses
        // faded with their distance. PINS STAY IN THE SPACE YOU SEE: a house's
        // interior is a room built far under the island, so pins across the
        // inside/outside line point through the ground. Only the buildings in the
        // house you are in (or out of doors, house 0) are pinned, and only when the
        // place counted from is in that space too; the card still counts them all.
        // False when the place is in another space.
        private static bool AddJobMarks(List<ArcMark> marks, JobReading read)
        {
            CommonStates you = _mn != null && _mn.gameMN != null && _mn.gameMN.pMove != null ? _mn.gameMN.pMove.common : null;
            if (you == null || Mathf.Abs(read.Place.y - you.transform.position.y) > OtherSpace)
            {
                return false;
            }
            int yourHouse = you.houseID;
            // a building the game has no icon for wears the job's own glyph
            int at = _workValues != null ? System.Array.IndexOf(_workValues, (int)read.Type) : -1;
            Sprite[] jobGlyphs = at >= 0 ? WorkIcons() : null;
            Sprite jobGlyph = jobGlyphs != null && at < jobGlyphs.Length ? jobGlyphs[at] : null;
            foreach (NeedFound n in read.Needs)
            {
                foreach (NeedSpot s in n.Spots)
                {
                    if (s.Place == null)
                    {
                        continue;
                    }
                    ItemInfo info = s.Place.GetComponent<ItemInfo>();
                    if (info != null ? info.houseID != yourHouse
                        : Mathf.Abs(s.Place.transform.position.y - you.transform.position.y) > OtherSpace)
                    {
                        continue;
                    }
                    Sprite glyph = info != null ? ItemSprite(info.itemKey) : null;
                    marks.Add(new ArcMark
                    {
                        Kind = ArcKind.Pin, At = PinTop(s.Place.transform, 2.2f), Tint = JobPinTint,
                        Far = !s.InReach, SaysMetres = !s.InReach, Sprite = glyph ?? n.Icon ?? jobGlyph, Icon = "st_house",
                        Name = n.Spec.Label, Metres = s.Metres,
                    });
                }
            }
            return true;
        }

        // SET PLACE SHOWS THE JOB TOO: while a worker's place is being picked, their
        // job's buildings are pinned as counted from the spot under the pointer, so
        // the player sees which would be in reach before choosing. Read again when
        // the spot moves or every half second.
        private static JobReading _placeJob;
        private static Vector3 _placeJobAt;

        internal static void AddPlaceJobMarks(List<ArcMark> marks, CommonStates who, Vector3 place, float rad)
        {
            NPCMove move = who != null ? who.nMove : null;
            NPCMove.WorkType type = move != null ? move.workType : NPCMove.WorkType.None;
            NeedSpec[] specs = type != NPCMove.WorkType.None ? JobNeedSpecs(type) : null;
            if (specs == null || _mn == null || _mn.buildMN == null || _mn.buildMN.workPlaceList == null)
            {
                _placeJob = null;
                return;
            }
            float now = Time.unscaledTime;
            if (_placeJob == null || _placeJob.Who != who || _placeJob.Type != type
                || (place - _placeJobAt).sqrMagnitude > 0.04f || now - _placeJob.At > 0.5f)
            {
                _placeJob = ReadJobFrom(who, type, specs, place, JobSearch + Mathf.Max(0f, rad), now);
                _placeJobAt = place;
            }
            AddJobMarks(marks, _placeJob);
        }

        // the job under the pointer: a row of the open list, or the closed
        // field's own choice
        private static bool HoveredJob(out NPCMove.WorkType type)
        {
            type = NPCMove.WorkType.None;
            if (_jobDrop == null || !_jobDrop.Shown || _workValues == null)
            {
                return false;
            }
            int i = _jobDrop.HotRow;
            if (i < 0 && _jobDrop.FaceHovered)
            {
                i = _jobDrop.Index;
            }
            if (i < 0 || i >= _workValues.Length)
            {
                return false;
            }
            type = (NPCMove.WorkType)_workValues[i];
            return type != NPCMove.WorkType.None && type != NPCMove.WorkType.Repair;
        }

        // ---- for the harness, read-only ----

        // every WorkPlace by WorkType and item key, and how many of each
        internal static string WorkPlaceDump()
        {
            if (_mn == null || _mn.buildMN == null || _mn.buildMN.workPlaceList == null)
            {
                return "no build manager";
            }
            var counts = new SortedDictionary<string, int>();
            foreach (WorkPlace wp in _mn.buildMN.workPlaceList)
            {
                if (wp == null) { continue; }
                ItemInfo info = wp.GetComponent<ItemInfo>();
                string k = wp.workType + " " + (info != null ? info.itemKey : "?")
                    + (wp.gameObject.activeInHierarchy ? string.Empty : " (inactive)");
                counts.TryGetValue(k, out int n);
                counts[k] = n + 1;
            }
            var sb = new System.Text.StringBuilder();
            foreach (KeyValuePair<string, int> kv in counts)
            {
                sb.Append(kv.Key).Append(" x").Append(kv.Value).Append('\n');
            }
            return sb.ToString();
        }

        // the Needs of every job for someone by name, or for the person whose
        // Job field was laid out last, and what the pins would show now
        internal static string JobNeedsDump(string name)
        {
            CommonStates who = _jobPlate != null ? _jobPlate.Owner : null;
            if (!string.IsNullOrEmpty(name))
            {
                who = null;
                foreach (CommonStates c in Object.FindObjectsOfType<CommonStates>())
                {
                    if (c != null && c.charaName == name && c.nMove != null) { who = c; break; }
                }
            }
            if (who == null)
            {
                return "nobody: no Job field laid out, or no one by that name";
            }
            HarvestOrderLabels();
            JobOrigin(who, out Vector3 place, out float reach);
            var sb = new System.Text.StringBuilder();
            sb.Append(who.charaName).Append(" place ").Append(place.ToString("F1")).Append(" reach ")
                .Append(reach.ToString("0.#", CultureInfo.InvariantCulture)).Append(" m; hovered ")
                .Append(HoveredJob(out NPCMove.WorkType hovered) ? hovered.ToString() : "none")
                .Append("; pins ").Append(_jobArcs != null ? _jobArcs.Dump().Replace('\n', ' ') : "none").Append('\n');
            for (int i = 0; _workValues != null && i < _workValues.Length; i++)
            {
                var type = (NPCMove.WorkType)_workValues[i];
                JobReading read = ReadJob(who, type);
                if (read == null) { continue; }
                sb.Append(type).Append(':');
                foreach (NeedFound n in read.Needs)
                {
                    sb.Append("  ").Append(n.Spec.Label).Append(" [").Append(n.State).Append("] ").Append(n.Value)
                        .Append(n.Icon != null ? " (icon " + n.Icon.name + ")" : " (no icon)");
                    foreach (NeedSpot s in n.Spots)
                    {
                        ItemInfo info = s.Place != null ? s.Place.GetComponent<ItemInfo>() : null;
                        sb.Append(" {").Append(info != null ? info.itemKey : "?").Append(' ')
                            .Append(s.Metres.ToString("0.0", CultureInfo.InvariantCulture)).Append(s.InReach ? " in" : " out").Append('}');
                    }
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
