using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Shared
{
    // THE GAME'S BETA-ONLY MEMBERS, IN ONE PLACE. The mods build against the beta, but the
    // normal game (Steam's default branch) is older and lacks some of what the beta added.
    // Mono compiles a method on its first call, and a method naming a member the running
    // game does not have fails as a whole: MissingMethodException or TypeLoadException at
    // the caller, every call (0.9.11 on 2026/09/03--11:45: a rack's acts every frame, a
    // friend's sheet). So a beta-only member is never named in a mod's code: it is reached
    // here, by reflection, with the normal game's meaning when it is missing.
    // The build fails on a direct use of a known beta-only member (the compat check).
    //
    // Shared SOURCE: each mod compiles its own copy.
    internal static class GameCompat
    {
        // ---------- who you play (beta 26642668: taking control of a friend) ----------

        // GameManager.CurrentPlayer's own body, which the normal game has no property for
        internal static CommonStates Played(GameManager gm)
        {
            if (gm == null || gm.player == null)
            {
                return null;
            }
            return gm.player.GetComponent<CommonStates>();
        }

        // GameManager.IsCurrentPlayer: the one you play right now
        internal static bool IsPlayed(GameManager gm, CommonStates who)
        {
            return who != null && ReferenceEquals(who, Played(gm));
        }

        private static Func<GameManager, CommonStates, bool> _controlled;
        private static bool _controlledLooked;

        // GameManager.IsControlledNpc: a friend played in place of the hero; nobody on the
        // normal game, where only a hero is ever played
        internal static bool IsControlledNpc(GameManager gm, CommonStates who)
        {
            if (gm == null || who == null)
            {
                return false;
            }
            if (!_controlledLooked)
            {
                _controlledLooked = true;
                MethodInfo m = AccessTools.Method(typeof(GameManager), "IsControlledNpc", new[] { typeof(CommonStates) });
                if (m != null)
                {
                    _controlled = (Func<GameManager, CommonStates, bool>)Delegate.CreateDelegate(typeof(Func<GameManager, CommonStates, bool>), m);
                }
            }
            return _controlled != null && _controlled(gm, who);
        }

        // ---------- items ----------

        private static Action<ItemManager, ItemData, int, bool> _getItem3;
        private static Action<ItemManager, ItemData, int> _getItem2;

        // ItemManager.GetItem: beta 27625043 added an optional `crafted` (a crafted animal
        // gets its life, and is refused when too heavy to carry). A direct call binds to one
        // build's signature only, and crafting made nothing on the other (GitHub #40)
        internal static void GetItem(ItemManager itemMN, ItemData item, int count, bool crafted = false)
        {
            if (_getItem3 == null && _getItem2 == null)
            {
                MethodInfo m = AccessTools.Method(typeof(ItemManager), "GetItem", new[] { typeof(ItemData), typeof(int), typeof(bool) });
                if (m != null)
                {
                    _getItem3 = (Action<ItemManager, ItemData, int, bool>)Delegate.CreateDelegate(typeof(Action<ItemManager, ItemData, int, bool>), m);
                }
                else
                {
                    m = AccessTools.Method(typeof(ItemManager), "GetItem", new[] { typeof(ItemData), typeof(int) });
                    if (m == null)
                    {
                        throw new MissingMethodException("ItemManager.GetItem: no signature this mod knows");
                    }
                    _getItem2 = (Action<ItemManager, ItemData, int>)Delegate.CreateDelegate(typeof(Action<ItemManager, ItemData, int>), m);
                }
            }
            if (_getItem3 != null) { _getItem3(itemMN, item, count, crafted); }
            else { _getItem2(itemMN, item, count); }
        }

        // ---------- the party ----------

        private static MethodInfo _removeFollow;

        // NPCManager.RemoveFollow: the beta added an optional `carry`, so a direct call
        // binds to one build's signature only; the optional ones keep their defaults
        internal static void RemoveFollow(NPCManager npcMN, CommonStates who)
        {
            if (npcMN == null)
            {
                return;
            }
            if (_removeFollow == null)
            {
                _removeFollow = AccessTools.Method(typeof(NPCManager), "RemoveFollow");
            }
            ParameterInfo[] ps = _removeFollow.GetParameters();
            object[] args = new object[ps.Length];
            args[0] = who;
            for (int i = 1; i < ps.Length; i++)
            {
                args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
            }
            _removeFollow.Invoke(npcMN, args);
        }

        // ---------- free mode (beta 26642668: MadIsland.FreeMode) ----------

        private static PropertyInfo _npcRoomActive;
        private static MethodInfo _networkScene, _facilityBusy;
        private static bool _freeLooked;

        private static void LookFree()
        {
            if (_freeLooked)
            {
                return;
            }
            _freeLooked = true;
            Type room = AccessTools.TypeByName("MadIsland.FreeMode.FreeNpcRoom");
            Type coop = AccessTools.TypeByName("MadIsland.FreeMode.FreeCoopSession");
            _npcRoomActive = room != null ? AccessTools.Property(room, "Active") : null;
            _networkScene = coop != null ? AccessTools.Method(coop, "NetworkScene", new[] { typeof(Component) }) : null;
            _facilityBusy = coop != null ? AccessTools.Method(coop, "FacilityBusy", new[] { typeof(Component) }) : null;
        }

        // FreeNpcRoom.Active != null: a free-mode NPC room is open (never on the normal game)
        internal static bool FreeNpcRoomOpen()
        {
            LookFree();
            return _npcRoomActive != null && _npcRoomActive.GetValue(null, null) != null;
        }

        // FreeCoopSession.NetworkScene(owner) || FacilityBusy(owner): co-op owns this one
        // (no co-op on the normal game)
        internal static bool CoopHolds(Component owner)
        {
            LookFree();
            return (_networkScene != null && (bool)_networkScene.Invoke(null, new object[] { owner }))
                || (_facilityBusy != null && (bool)_facilityBusy.Invoke(null, new object[] { owner }));
        }
    }
}
