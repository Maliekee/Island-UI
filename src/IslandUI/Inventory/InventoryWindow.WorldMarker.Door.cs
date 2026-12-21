using IslandUI.UI;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    internal static partial class InventoryWindow
    {
        // ---------- a door between you and your target ----------

        // A HOUSE'S INTERIOR IS A ROOM 25 m UNDER IT (BuildManager.SetHouse), so
        // a person in there seen from outside - or outside, seen from in there -
        // stands where your screen means nothing: the arrow pointed underground,
        // or up into the sky. The marker then stands on the door between you,
        // with a tag under it - the house's glyph and "Inside" or "Outside" -
        // so it reads as "behind this door", not as the house being the
        // target. No ground ring; off the screen the arrow and the distance
        // lead to the door. The tag once had a pin down to the door's foot;
        // it read as a stray arrow (Forgejo #62).
        // THE CHIP, the house's glyph and "Inside" or "Outside" on a small
        // plate: the target's marker wears one (_doorChip), and so does a column
        // of light markers behind one door (InventoryWindow.Combat.cs)
        private sealed class DoorChip
        {
            internal Image Plate, Glyph;
            internal TMPro.TextMeshProUGUI Text;
            internal bool Built => Plate != null;   // gone with the scene
        }
        private static DoorChip _doorChip;
        private static bool _doorTagShown;
        private const float IndoorsDrop = 8f;      // metres: interiors are some 25 m down
        private const float DoorTagH = 15f;
        private const float DoorTagGap = 3f;
        private const float DoorTagExtra = DoorTagGap + DoorTagH;
        private const float DoorTagLift = 2.8f;    // metres over the door's foot: its lintel

        // WHERE YOU SEE THEM: their feet, or the door between you when there is
        // one. Everything that points at a person or says how far they are goes
        // through here - the target's marker, the fight's light markers and
        // their rim arrows, the combat list's distances - so a person indoors is
        // never pointed at under the ground by one of them and at the door by
        // another (the light markers' arrows pointed straight down), nor a
        // person outside, seen from in a tent, up in the sky (they pointed up).
        internal static Vector3 SeenAt(CommonStates who, out bool behind)
        {
            return SeenAt(who, out behind, out _);
        }

        // ...and the house whose door it is, when you are out and they are in it
        internal static Vector3 SeenAt(CommonStates who, out bool behind, out DoorNPC house)
        {
            behind = DoorBetween(who != null ? who.transform : null, who, null, out Vector3 door, out _, out house);
            return behind ? door : who.transform.position;
        }

        // The door between you, if one is. Every pair of places:
        //   you out, they out          none
        //   you out, they in a room    that house's door (out_door), "Inside"
        //   you in a room, they out    your way out (in_door), "Outside"
        //   you in a room, they in another, or out of it: your way out
        //   you and they in one room   none
        // Which room you are in: GameManager.tmpHouse, set by the door you came
        // through (DoorScript.EnterDoor / UseDoor) to its house's id - a house
        // you built has a positive one, a village tent a NEGATIVE one (-10),
        // and 0 is out (YourRoom). Which room they are in: NPCManager.HouseIn
        // sets nMove.house for villagers and natives alike, but only when they
        // go in to sleep; a village tent's natives stand in its room with none,
        // and are the tent's by where they stand (RoomOf, HouseOver). A thing
        // in there is the house's by HouseOf.
        private static bool DoorBetween(CommonStates who, out Vector3 door, out bool inside)
        {
            return DoorBetween(who != null ? who.transform : null, who, null, out door, out inside);
        }

        private static bool DoorBetween(GameObject prop, out Vector3 door, out bool inside)
        {
            return DoorBetween(prop != null ? prop.transform : null, null, prop, out door, out inside);
        }

        private static bool DoorBetween(Transform target, CommonStates who, GameObject prop, out Vector3 door, out bool inside)
        {
            return DoorBetween(target, who, prop, out door, out inside, out _);
        }

        private static bool DoorBetween(Transform target, CommonStates who, GameObject prop, out Vector3 door, out bool inside,
            out DoorNPC theirs)
        {
            door = Vector3.zero;
            inside = false;
            theirs = null;
            GameObject player = _mn != null && _mn.gameMN != null ? _mn.gameMN.player : null;
            if (player == null || target == null)
            {
                return false;
            }
            Vector3 me = player.transform.position, them = target.position;
            DoorNPC yours = YourRoom(me);
            if (yours == null)
            {
                if (them.y > me.y - IndoorsDrop)
                {
                    return false;   // both outside
                }
                DoorNPC house = RoomOf(who, prop, them);
                if (house == null)
                {
                    return false;
                }
                door = house.door != null ? house.door.transform.position : house.transform.position;
                inside = true;
                theirs = house;
                return true;
            }
            if (Mathf.Abs(them.y - me.y) < IndoorsDrop && RoomOf(who, prop, them) == yours)
            {
                return false;   // the same room
            }
            Transform exit = WayOut(yours, me);
            if (exit == null)
            {
                return false;
            }
            door = exit.position;
            return true;
        }

        // the room you are in, or null when out: GameManager.tmpHouse says
        // whether (0 is out); a house you built is found by its id, a village
        // tent (its id negative) by where you stand. Once a frame.
        private static int _yoursFrame = -1;
        private static DoorNPC _yours;

        private static DoorNPC YourRoom(Vector3 me)
        {
            if (_yoursFrame == Time.frameCount)
            {
                return _yours;
            }
            _yoursFrame = Time.frameCount;
            _yours = null;
            int id = _mn.gameMN.tmpHouse;
            if (id == 0)
            {
                return null;
            }
            BuildManager build = _mn.buildMN;
            for (int i = 0; id > 0 && build != null && build.houses != null && i < build.houses.Count; i++)
            {
                if (build.houses[i] != null && build.houses[i].houseID == id)
                {
                    _yours = build.houses[i].GetComponent<DoorNPC>();
                    break;
                }
            }
            if (_yours == null)
            {
                _yours = HouseOver(me);
            }
            return _yours;
        }

        // the room a person or a thing stands in: the house the game gave them,
        // while they are under it, or the one over where they stand
        private static DoorNPC RoomOf(CommonStates who, GameObject prop, Vector3 at)
        {
            DoorNPC house = who != null ? (who.nMove != null ? who.nMove.house : null) : HouseOf(prop);
            if (house != null && at.y < house.transform.position.y - IndoorsDrop)
            {
                return house;
            }
            return HouseOver(at);
        }

        // the house a thing stands in: the interior is the house's child
        // (DoorNPC.interiorGrp), and what you build in there carries the
        // house's id (ItemInfo.houseID, BuildManager)
        private static DoorNPC HouseOf(GameObject prop)
        {
            if (prop == null)
            {
                return null;
            }
            DoorNPC house = prop.GetComponentInParent<DoorNPC>();
            if (house != null)
            {
                return house;
            }
            ItemInfo info = prop.GetComponent<ItemInfo>();
            BuildManager build = _mn != null ? _mn.buildMN : null;
            if (info == null || info.houseID == 0 || build == null || build.houses == null)
            {
                return null;
            }
            for (int i = 0; i < build.houses.Count; i++)
            {
                if (build.houses[i] != null && build.houses[i].houseID == info.houseID)
                {
                    return build.houses[i].GetComponent<DoorNPC>();
                }
            }
            return null;
        }

        // THE HOUSE OVER A ROOM: its interior stands straight under it
        // (BuildManager.SetHouse moves only the y), so the one whose ground is
        // nearest above the spot, within a room's reach, and whose room is down
        // there. Every DoorNPC of the scene - the village tents are not in
        // BuildManager.houses - gathered again every few seconds, and only when
        // someone stands under you with no house of their own.
        private const float RoomReach = 20f;       // metres across the ground from the house to a corner of its room
        private const float HousesFor = 5f;        // seconds a gathering of the houses is kept
        private static DoorNPC[] _houses;
        private static float _housesAt = -100f;

        private static DoorNPC HouseOver(Vector3 spot)
        {
            float now = Time.unscaledTime;
            if (_houses == null || now - _housesAt > HousesFor)
            {
                _houses = Object.FindObjectsOfType<DoorNPC>();
                _housesAt = now;
            }
            DoorNPC best = null;
            float bestD = RoomReach * RoomReach;
            for (int i = 0; i < _houses.Length; i++)
            {
                DoorNPC h = _houses[i];
                if (h == null || h.door == null || !h.gameObject.activeInHierarchy) { continue; }
                Vector3 at = h.transform.position;
                if (spot.y > at.y - IndoorsDrop) { continue; }   // not under this one
                float dx = at.x - spot.x, dz = at.z - spot.z, d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = h; }
            }
            return best;
        }

        // THE HOUSE AS DRAWN, outside: the box round its renderers above the
        // ground (its room's are 25 m down), once a house - houses do not move
        private static readonly System.Collections.Generic.Dictionary<DoorNPC, Bounds> Exteriors =
            new System.Collections.Generic.Dictionary<DoorNPC, Bounds>();
        private static readonly Vector3[] ExteriorCorners = new Vector3[8];

        // where its drawing ends on the screen, left and right, in pixels
        internal static bool ExteriorOnScreen(DoorNPC house, Camera camera, out float left, out float right)
        {
            left = right = 0f;
            if (house == null || camera == null) { return false; }
            if (!Exteriors.TryGetValue(house, out Bounds box))
            {
                bool any = false;
                float ground = house.transform.position.y - IndoorsDrop;
                foreach (Renderer r in house.GetComponentsInChildren<Renderer>())
                {
                    if (r.bounds.min.y < ground) { continue; }
                    if (!any) { box = r.bounds; any = true; } else { box.Encapsulate(r.bounds); }
                }
                if (!any) { box = new Bounds(house.transform.position, Vector3.zero); }
                Exteriors[house] = box;
            }
            Vector3 lo = box.min, hi = box.max;
            for (int i = 0; i < 8; i++)
            {
                ExteriorCorners[i] = new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z);
            }
            left = float.MaxValue;
            right = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = camera.WorldToScreenPoint(ExteriorCorners[i]);
                if (p.z <= 0f) { return false; }
                left = Mathf.Min(left, p.x);
                right = Mathf.Max(right, p.x);
            }
            return box.size.sqrMagnitude > 0f;
        }

        // the inner door of the house you are in (DoorScript "in_door", the one
        // that sets GameManager.tmpHouse back to 0), found once per house
        private static DoorNPC _wayOutFor;
        private static Transform _wayOut;

        private static Transform WayOut(DoorNPC house, Vector3 here)
        {
            if (_wayOutFor == house && _wayOut != null)
            {
                return _wayOut;
            }
            _wayOutFor = house;
            _wayOut = house.transform.Find("in_door");
            if (_wayOut == null)
            {
                // laid out otherwise: the nearest inner door
                float best = float.MaxValue;
                foreach (DoorScript d in Object.FindObjectsOfType<DoorScript>())
                {
                    if (d.name != "in_door") { continue; }
                    float far = (d.transform.position - here).sqrMagnitude;
                    if (far < best) { best = far; _wayOut = d.transform; }
                }
            }
            return _wayOut;
        }

        private static DoorChip BuildDoorChip(Transform parent)
        {
            var chip = new DoorChip();
            chip.Plate = Theme.KitImage(parent, "DoorTag", "kit_emblem_plate", 20, Color.white);
            chip.Plate.raycastTarget = false;
            chip.Glyph = Theme.KitImage(chip.Plate.transform, "Glyph", "kit_paper", 0, MarkerCream);
            chip.Glyph.sprite = HudGlyphs.Get("home");
            chip.Glyph.preserveAspect = true;
            chip.Glyph.raycastTarget = false;
            chip.Text = Theme.MakeKitText(chip.Plate.transform, "Words", 8f, MarkerCream, TMPro.TextAlignmentOptions.MidlineLeft, true);
            SetMarkerFont(chip.Text, true);
            chip.Text.enableWordWrapping = false;
            chip.Text.raycastTarget = false;
            chip.Plate.gameObject.SetActive(false);
            return chip;
        }

        // centred under a box `width` wide, its top `top` down from the
        // parent's top (Theme.Place's units); the box over it names them
        private static void PaintDoorChip(DoorChip chip, bool inside, float width, float top)
        {
            string words = inside ? Shared.Loc.Get("marker.door.inside", "Inside") : Shared.Loc.Get("marker.door.outside", "Outside");
            if (chip.Text.text != words) { chip.Text.text = words; }
            const float glyph = 9f, padL = 5f, gap = 3.5f, padR = 6f;
            float textW = Mathf.Ceil(chip.Text.GetPreferredValues(words).x);
            float tagW = padL + glyph + gap + textW + padR;
            Theme.Place(chip.Plate, (width - tagW) * .5f, top, tagW, DoorTagH);
            Theme.Place(chip.Glyph, padL, (DoorTagH - glyph) * .5f, glyph, glyph);
            Theme.Place(chip.Text, padL + glyph + gap, 0f, textW + 1f, DoorTagH);
            if (!chip.Plate.gameObject.activeSelf) { chip.Plate.gameObject.SetActive(true); }
            chip.Plate.transform.SetAsLastSibling();
        }

        private static void DoorChipOff(DoorChip chip)
        {
            if (chip != null && chip.Built && chip.Plate.gameObject.activeSelf) { chip.Plate.gameObject.SetActive(false); }
        }

        // back to the plain marker: every other paint calls this first
        private static void DoorTagOff()
        {
            if (!_doorTagShown)
            {
                return;
            }
            _doorTagShown = false;
            // gone with the marker it was built on; PaintDoorTag makes it again
            DoorChipOff(_doorChip);
        }

        // after PlaceWorldMarker, which kept DoorTagExtra free under the marker
        // (and under its status footer, footer high)
        private static void PaintDoorTag(bool inside, float width, float height, float footer)
        {
            if (_doorChip == null || !_doorChip.Built) { _doorChip = BuildDoorChip(_worldMarker.transform); }
            _doorTagShown = true;
            PaintDoorChip(_doorChip, inside, width, height + footer + DoorTagGap);
        }
    }
}
