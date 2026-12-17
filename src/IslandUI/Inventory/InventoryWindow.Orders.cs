using System.Collections.Generic;
using IslandUI.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    // InventoryWindow — The Orders aspect.
    internal static partial class InventoryWindow
    {
        // ---- the Orders aspect: theirs only, the standing settings about an NPC ----
        //
        // Vanilla's order tab, redistributed: combat role and job as dropdowns
        // (a radio per option would be seventeen rows), the permission
        // toggles as check chips, and the buttons vanilla hangs under the
        // sheet - Call, Banish - as planks (its Return is Warp to place, in
        // WHERE THEY STAND: Forgejo #133). Labels are the game's
        // own, read off the buttons that call OrderChange / WorkChange /
        // NPCOptionChange, which also says which options exist (there is no
        // Fishing button, though WorkType has the value).

        private static string[] _combatLabels;
        private static string[] _workLabels;
        private static int[] _workValues;
        private static string[] _optionLabels;
        private static int[] _optionValues;
        private static Sprite[] _workIcons;
        private static int _orderLabelsGeneration = -1;

        // read at use, not held: a language switch must reach them
        private static string[] CombatFallback => new[]
        {
            Shared.Loc.Get("orders.combat.name.aggressor", "Aggressor"),
            Shared.Loc.Get("orders.combat.name.defender", "Defender"),
            Shared.Loc.Get("orders.combat.name.survivor", "Survivor"),
            Shared.Loc.Get("orders.combat.name.guarder", "Guarder"),
        };

        private static string[] WorkFallback => new[]
        {
            Shared.Loc.Get("orders.job.name.none", "None"),
            Shared.Loc.Get("orders.job.name.food", "Food"),
            Shared.Loc.Get("orders.job.name.log", "Log"),
            Shared.Loc.Get("orders.job.name.mine", "Mine"),
            Shared.Loc.Get("orders.job.name.harvest", "Harvest"),
            Shared.Loc.Get("orders.job.name.farm", "Farm"),
            Shared.Loc.Get("orders.job.name.livestock", "Livestock"),
            Shared.Loc.Get("orders.job.name.excavate", "Excavate"),
            Shared.Loc.Get("orders.job.name.train", "Train"),
            Shared.Loc.Get("orders.job.name.fishing", "Fishing"),
            Shared.Loc.Get("orders.job.name.repair", "Repair"),
            Shared.Loc.Get("orders.job.name.cleaning", "Cleaning"),
        };

        private static string[] OptionFallback => new[]
        {
            Shared.Loc.Get("orders.option.house", "Enter/Exit house"),
            Shared.Loc.Get("orders.option.love", "Allow love"),
            Shared.Loc.Get("orders.option.sex", "Allow sex"),
        };

        private static string[] ActionLabels => new[]
        {
            Shared.Loc.Get("orders.action.call", "Call"),
            Shared.Loc.Get("orders.action.banish", "Banish"),
        };

        private static void HarvestOrderLabels()
        {
            // harvested again after a language switch: the fallbacks are ours, the
            // buttons' words the game's, and either may have changed
            if (_combatLabels != null && _orderLabelsGeneration == Shared.Loc.Generation)
            {
                return;
            }
            _orderLabelsGeneration = Shared.Loc.Generation;
            string[] combatFallback = CombatFallback;
            string[] workFallback = WorkFallback;
            string[] optionFallback = OptionFallback;
            Canvas root = _mn != null && _mn.uiMN != null && _mn.uiMN.itemDescPanel != null
                ? _mn.uiMN.itemDescPanel.GetComponentInParent<Canvas>() : null;
            root = root != null ? root.rootCanvas : null;
            // the buttons speak the game's language: in another, ours (Forgejo #92)
            bool theirs = GameWords.SpeaksOurs;
            int combatCount = System.Enum.GetValues(typeof(NPCMove.OrderType)).Length;
            _combatLabels = new string[combatCount];
            for (int i = 0; i < combatCount; i++)
            {
                _combatLabels[i] = (theirs ? ButtonLabel(root, "OrderChange", i) : null)
                    ?? (i < combatFallback.Length ? combatFallback[i] : Shared.Loc.Get("orders.combat.name.other", "Role {0}", i));
            }
            int workCount = System.Enum.GetValues(typeof(NPCMove.WorkType)).Length;
            var works = new List<int>();
            var workLabels = new List<string>();
            for (int i = 0; i < workCount; i++)
            {
                string label = ButtonLabel(root, "WorkChange", i);
                if (label == null && root != null)
                {
                    continue;   // no button for it: the game does not offer this job
                }
                if (!theirs)
                {
                    label = null;
                }
                works.Add(i);
                workLabels.Add(label ?? (i < workFallback.Length ? workFallback[i] : Shared.Loc.Get("orders.job.name.other", "Job {0}", i)));
            }
            if (works.Count == 0)
            {
                for (int i = 0; i < workFallback.Length; i++) { works.Add(i); workLabels.Add(workFallback[i]); }
            }
            _workValues = works.ToArray();
            _workLabels = workLabels.ToArray();
            var opts = new List<int>();
            var optLabels = new List<string>();
            for (int i = 0; i < 11; i++)
            {
                string label = ButtonLabel(root, "NPCOptionChange", i);
                if (label == null)
                {
                    continue;
                }
                opts.Add(i);
                optLabels.Add(label);
            }
            if (opts.Count == 0)
            {
                for (int i = 0; i < optionFallback.Length; i++) { opts.Add(i); optLabels.Add(optionFallback[i]); }
            }
            _optionValues = opts.ToArray();
            _optionLabels = optLabels.ToArray();
        }

        // The localised text on the button that calls `method(arg)`, or null
        // when there is no such button
        private static string ButtonLabel(Canvas root, string method, int arg)
        {
            // Scoped to the STATUS panel: the NPC menu and the follower panel
            // carry buttons with the same calls, and the canvas-wide search
            // prefers whichever is live - which handed back a prefab-Japanese
            // label from a panel that never localises
            Transform scope = _mn != null && _mn.uiMN != null && _mn.uiMN.statusPanel != null
                ? _mn.uiMN.statusPanel.transform : null;
            if (scope == null)
            {
                return null;
            }
            GameObject button = Theme.FindByPersistentCall(scope, method, arg);
            if (button == null)
            {
                return null;
            }
            TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
            string label = text != null ? LocalisedLabel(text.gameObject) : null;
            if (string.IsNullOrEmpty(label))
            {
                label = LocalisedLabel(button);
            }
            if (string.IsNullOrEmpty(label) && text != null)
            {
                label = text.text;
            }
            return string.IsNullOrEmpty(label) ? null : label.Trim();
        }

        // WHAT EACH STANCE AND JOB DOES, as rich tips (TipCard, job-tips.png B):
        // vanilla's own status-panel tips (TextManager.orderTips / workTips, shown
        // by UIManager.OrderInfo / WorkInfo), which ship only in Japanese,
        // translated and checked against the work code (art/ref/job-tips/texts.md).
        // THE TITLE IS THE ROW'S OWN WORD, as the game labels the button: hovering
        // "Log" must not read "Wood". By position in the lists, like the labels.
        // Read at use, not held: a language switch must reach them.
        private static string[] CombatTips
        {
            get
            {
                HarvestOrderLabels();
                string[] does =
                {
                    Shared.Loc.Get("orders.combat.aggressive.help", "Attacks every enemy on sight."),
                    Shared.Loc.Get("orders.combat.defensive.help", "Fights back when attacked, and does not chase.\nWhile following: attacks whoever is hostile to you."),
                    Shared.Loc.Get("orders.combat.survival.help", "Does not fight. Takes no damage."),
                    Shared.Loc.Get("orders.combat.guard.help", "Attacks scouts and raiders on sight, and does not sleep at night.\nWhile following: as Aggressor."),
                };
                string kind = Shared.Loc.Get("orders.combat", "Combat");
                var tips = new string[_combatLabels.Length];
                for (int i = 0; i < tips.Length && i < does.Length; i++)
                {
                    // one line of what it does: no heading for a card of one part
                    tips[i] = TipCard.Titled(_combatLabels[i], null, kind).Section(null).Paragraph(does[i]);
                }
                return tips;
            }
        }

        // `who`: whose area the Needs rows are ticked against (null: unticked)
        private static string[] WorkTipsFor(CommonStates who)
        {
            HarvestOrderLabels();
            Sprite[] icons = WorkIcons();
            var tips = new string[_workValues.Length];
            for (int i = 0; i < tips.Length; i++)
            {
                tips[i] = JobCard((NPCMove.WorkType)_workValues[i], _workLabels[i], icons[i], who);
            }
            return tips;
        }

        // the open Job list's quiet second line per row (job-tips.png C)
        private static string[] WorkSubtitles
        {
            get
            {
                HarvestOrderLabels();
                var subs = new string[_workValues.Length];
                for (int i = 0; i < subs.Length; i++)
                {
                    subs[i] = JobShort((NPCMove.WorkType)_workValues[i]);
                }
                return subs;
            }
        }

        // the job's glyph, as the roster row wears it (FriendWorkCheck)
        private static Sprite[] WorkIcons()
        {
            if (_workIcons == null || _workIcons.Length != _workValues.Length)
            {
                _workIcons = new Sprite[_workValues.Length];
                for (int i = 0; i < _workValues.Length; i++)
                {
                    var type = (NPCMove.WorkType)_workValues[i];
                    _workIcons[i] = type != NPCMove.WorkType.None && _mn != null && _mn.uiMN != null
                        ? Emotion(_mn.uiMN.GetWorkImage(type)) : null;
                }
            }
            return _workIcons;
        }

        private static string JobShort(NPCMove.WorkType type)
        {
            switch (type)
            {
                case NPCMove.WorkType.None: return Shared.Loc.Get("orders.job.short.none", "No work, libido recovers faster");
                case NPCMove.WorkType.Food: return Shared.Loc.Get("orders.job.short.food", "Food into the food box");
                case NPCMove.WorkType.Wood: return Shared.Loc.Get("orders.job.short.log", "Wood into the lumber yard");
                case NPCMove.WorkType.Stone: return Shared.Loc.Get("orders.job.short.mine", "Stone into the quarry");
                case NPCMove.WorkType.Harvest: return Shared.Loc.Get("orders.job.short.harvest", "Branches, leaves, fibre into the harvest box");
                case NPCMove.WorkType.Planter: return Shared.Loc.Get("orders.job.short.farm", "Tends planters, harvest into the box");
                case NPCMove.WorkType.Breed: return Shared.Loc.Get("orders.job.short.livestock", "Pigs, milk, wool and feathers");
                case NPCMove.WorkType.Dig: return Shared.Loc.Get("orders.job.short.excavate", "Soil into the dig site");
                case NPCMove.WorkType.Training: return Shared.Loc.Get("orders.job.short.train", "Sandbag practice, gains experience");
                case NPCMove.WorkType.Fishing: return Shared.Loc.Get("orders.job.short.fishing", "Fish into the fishing pond");
                case NPCMove.WorkType.Repair: return Shared.Loc.Get("orders.job.short.repair", "Fixes damaged buildings");
                case NPCMove.WorkType.Cleaning: return Shared.Loc.Get("orders.job.short.cleaning", "Bodies into the trash can");
                default: return null;
            }
        }

        // A job's card: its glyph and word, NEEDS (the buildings, one a row,
        // ticked against `who`'s area: JobNeeds.cs), WHAT IT DOES.
        private static string JobCard(NPCMove.WorkType type, string label, Sprite icon, CommonStates who)
        {
            string does;
            string note = null;
            switch (type)
            {
                case NPCMove.WorkType.None:
                    does = Shared.Loc.Get("orders.job.none.help", "Does no work. Libido recovers faster.");
                    break;
                case NPCMove.WorkType.Food:
                    does = Shared.Loc.Get("orders.job.food.help", "Gathers food and stores it in the food box.");
                    break;
                case NPCMove.WorkType.Wood:
                    does = Shared.Loc.Get("orders.job.wood.help", "Fells wood and stores it at the lumber yard.");
                    break;
                case NPCMove.WorkType.Stone:
                    does = Shared.Loc.Get("orders.job.stone.help", "Mines stone and stores it at the quarry.");
                    break;
                case NPCMove.WorkType.Harvest:
                    does = Shared.Loc.Get("orders.job.gathering.help", "Gathers branches, leaves, fibre and the like into the harvest box, and picks up what grows or lies within 10 m.");
                    break;
                case NPCMove.WorkType.Planter:
                    does = Shared.Loc.Get("orders.job.farming.help", "Tends the planters nearby and puts the harvest in the harvest box.");
                    break;
                case NPCMove.WorkType.Breed:
                    does = Shared.Loc.Get("orders.job.breeding.help", "Tends the animals nearby: the pig farm breeds pigs, the pen's cows, sheep and birds give milk, wool and feathers to the harvest box, and whoever is in the milker is fed and watered.");
                    break;
                case NPCMove.WorkType.Dig:
                    does = Shared.Loc.Get("orders.job.digging.help", "Digs up soil and stores it at the dig site.");
                    break;
                case NPCMove.WorkType.Training:
                    does = Shared.Loc.Get("orders.job.training.help", "Trains on the sandbag and gains experience.");
                    break;
                case NPCMove.WorkType.Fishing:
                    does = Shared.Loc.Get("orders.job.fishing.help", "Fishes, and stores the catch at the fishing pond.");
                    break;
                case NPCMove.WorkType.Repair:
                    does = Shared.Loc.Get("orders.job.repair.help", "Repairs damaged buildings, nearest their waiting place first.");
                    break;
                case NPCMove.WorkType.Cleaning:
                    does = Shared.Loc.Get("orders.job.cleaning.help", "Clears away bodies within 10 m. Human bodies and dropped body parts go into the nearest trash can, their belongings into the harvest box. Animals are butchered into the harvest box. Leaves anyone unconscious alone.");
                    note = Shared.Loc.Get("orders.job.cleaning.note", "Clothes go to a recycling machine, if there is one. The trash cans empty at noon and midnight. Not while following.");
                    break;
                default:
                    return null;
            }
            TipCard card = TipCard.Titled(label, icon, Shared.Loc.Get("orders.job", "Job"));
            NeedRows(card, type, who);
            return card.Section(Shared.Loc.Get("tip.does", "What it does")).Paragraph(does).Note(note);
        }

        // an item's name as the game prints it, or null where the game speaks
        // another language than ours (Forgejo #92) or does not know the key
        private static string GameItemName(string key)
        {
            if (!GameWords.SpeaksOurs || _mn == null || _mn.itemMN == null)
            {
                return null;
            }
            ItemData item = _mn.itemMN.FindItem(key);
            string name = item != null ? item.GetItemName() : null;
            return string.IsNullOrEmpty(name) ? null : name.Trim();
        }

        // For the harness: every stance and job tip as text, read-only
        internal static string OrderTipsDump()
        {
            var sb = new System.Text.StringBuilder();
            string[] combat = CombatTips;
            for (int i = 0; i < combat.Length; i++)
            {
                sb.Append(TipCard.Describe(combat[i])).Append("  [").Append(KitTooltip.Measure(combat[i])).Append("]\n");
            }
            string[] work = WorkTipsFor(_jobPlate != null ? _jobPlate.Owner : null);
            string[] subs = WorkSubtitles;
            for (int i = 0; i < work.Length; i++)
            {
                // the card laid out off screen: its size, and how many texts it used
                sb.Append(TipCard.Describe(work[i])).Append("  // ").Append(subs[i])
                    .Append("  [").Append(KitTooltip.Measure(work[i])).Append("]\n");
            }
            return sb.ToString();
        }

        // MAN AND YONA GET ONLY WHAT THE GAME GIVES THEM (GitHub #24). Vanilla
        // hides its Orders tab for the two player characters (UIManager.StatusChange,
        // npcID 0 and 1) and offers them, through the NPC menu's Move button, only
        // where they stand and their waiting pose. Combat stance, job, the
        // permission flags and Call took effect on them, so offering those was a
        // cheat, not a convenience. The setters refuse a player character, so no
        // door reaches them, unless Island Ex allows it. Saves that kept flags from before: PlayerPermissions.
        // The sheet still WRITES those rows for them, marked Refused, so the page
        // is the same height and shape as anyone's (Forgejo #239): the form draws
        // them ghosted, no hover, no press, a tip that says why.
        // Island Ex can allow each of the four kinds (Forgejo #246): every row
        // and setter asks PartnerSwitches, and a kind it allows is live for them
        // like anyone's.
        // On the beta the friend you have taken control of counts too: vanilla
        // hides her Orders tab, star and Banish (UIManager.cs:1420-1449), since
        // she is you for now (PlayedAs).
        internal static bool IsPlayerCharacter(CommonStates who)
        {
            return who != null && (who.npcID == 0 || who.npcID == 1
                || (_mn != null && PlayedAs.IsControlledNpc(_mn.gameMN, who)));
        }

        private static void WriteOrders(List<SheetLine> lines, CommonStates who)
        {
            HarvestOrderLabels();
            NPCMove move = who != null ? who.GetComponent<NPCMove>() : null;
            bool player = IsPlayerCharacter(who);
            bool noStance = PartnerSwitches.Refuses(who, PartnerSwitches.Stance);
            bool noJob = PartnerSwitches.Refuses(who, PartnerSwitches.Job);
            bool noFlags = PartnerSwitches.Refuses(who, PartnerSwitches.Permissions);
            bool noCall = PartnerSwitches.Refuses(who, PartnerSwitches.Call);
            lines.Add(Head(Shared.Loc.Get("orders.title", "Orders"), string.Empty, VanillaTabIcon(3)));
            int combat = move != null ? (int)move.orderType : 0;
            string refused = player ? TipRefusedPlayer : null;
            lines.Add(new SheetLine { Label = Shared.Loc.Get("orders.combat", "Combat"), Kind = LineDropdown, Arg = 0,
                Options = _combatLabels, Index = Mathf.Clamp(combat, 0, _combatLabels.Length - 1), Enabled = !noStance, Refused = noStance,
                Tip = noStance ? refused : combat >= 0 && combat < _combatLabels.Length ? CombatTips[combat] : null });
            int work = move != null ? System.Array.IndexOf(_workValues, (int)move.workType) : 0;
            // the open list: each row's one-line summary under its word, and its
            // card beside it on hover; the closed field's tip is the current job's
            string[] workTips = noJob ? null : WorkTipsFor(who);
            lines.Add(new SheetLine { Label = Shared.Loc.Get("orders.job", "Job"), Kind = LineDropdown, Arg = 1,
                Options = _workLabels, Icons = WorkIcons(), Index = Mathf.Max(0, work), Enabled = !noJob, Refused = noJob,
                Subtitles = WorkSubtitles, RowTips = workTips,
                Tip = noJob ? refused : work >= 0 && work < workTips.Length ? workTips[work] : null });
            // THE SPEED LIMIT IS GONE from target NPCs. It was moved here from
            // Status as a standing order, which it is - but it cannot do anything. Vanilla's
            // slider bottoms out at 1.0 and a follower's base speed IS about 1.0,
            // so Clamp(speed, 0, limit) returns the same number at every position
            // the control can reach; and runRate multiplies AFTER the clamp, so a
            // running follower ignores whatever it allowed anyway. A control that
            // cannot change what it names does not belong on a sheet.
            //
            // The reading is kept in the harness as SpeedDump, so this is
            // re-checkable if a patch moves the slider's floor.
            WriteStanding(lines, who, move);
            WritePoses(lines, who, move);
            lines.Add(Head(Shared.Loc.Get("orders.permissions", "Permissions"), string.Empty));
            for (int i = 0; i < _optionValues.Length; i++)
            {
                int id = _optionValues[i];
                // StatusChange case 3: the tenth option exists only for a
                // character the game has the animation for
                if (id == 10 && (_mn == null || _mn.sexMN == null || !_mn.sexMN.HasRapeAnimation(who)))
                {
                    continue;
                }
                bool allowed = who.sexInfo != null && id < who.sexInfo.Length && who.sexInfo[id] == 0;
                lines.Add(new SheetLine { Label = _optionLabels[i], Kind = LineOption, Arg = id,
                    On = allowed, Enabled = !noFlags, Refused = noFlags, Tip = noFlags ? refused : TipPermission(id) });
            }
            // EDIT DIALOGUE, under the flags that decide what they may do -
            // what someone may SAY is the same kind of standing fact. Only for
            // someone who already has lines (TalkEditLabel).
            string editLabel = TalkEditLabel(who);
            if (editLabel != null)
            {
                lines.Add(new SheetLine { Kind = LineActions, Enabled = true,
                    Arg = ActionsTalkEdit, Options = new[] { editLabel }, Tips = new[] { TipEditDialogue } });
            }
            lines.Add(new SheetLine { Kind = LineSpace });
            string[] actions = ActionLabels;
            // Banish is FireNPCCheck's, which never lets the players go: Call alone for them
            bool canFire = !player && _mn != null && _mn.npcMN != null && _mn.npcMN.FireNPCCheck(who.npcID);
            lines.Add(new SheetLine { Kind = LineActions, Enabled = !noCall, Refused = noCall,
                Options = canFire ? actions : new[] { actions[0] }, Tips = noCall ? new[] { refused } : TipOrderActions });
        }

        // UIManager.OrderChange / WorkChange, on the sheet's carrier
        private static void ChooseOrder(Plate plate, int which, int index)
        {
            CommonStates who = plate != null ? plate.Owner : null;
            NPCMove move = who != null ? who.GetComponent<NPCMove>() : null;
            if (move == null || (which == 0 && PartnerSwitches.Refuses(who, PartnerSwitches.Stance))
                || (which != 0 && which != DropPose && PartnerSwitches.Refuses(who, PartnerSwitches.Job)))
            {
                return;
            }
            if (which == 0)
            {
                move.tmpEnemy = null;
                move.orderType = (NPCMove.OrderType)Mathf.Clamp(index, 0, _combatLabels.Length - 1);
            }
            else if (which == DropPose)
            {
                PosePress(who, index);
                return;      // pressed through vanilla's own button, which does the rest
            }
            else if (_workValues != null && index >= 0 && index < _workValues.Length)
            {
                move.workType = (NPCMove.WorkType)_workValues[index];
                if (_mn != null && _mn.uiMN != null)
                {
                    _mn.uiMN.FriendWorkCheck(who);
                }
            }
            if (_mn != null && _mn.uiMN != null && _mn.gameMN != null && _mn.gameMN.menuNPC == who)
            {
                _mn.uiMN.OrderColorCheck();   // vanilla's own tab, should it be open
            }
            _nextSheetPaint = 0f;
        }

        // Call and Banish are vanilla coroutines that read menuNPC as
        // they run - Banish across a yes/no dialog - so rather than swap the
        // field around a call, the Focus is made explicit: this column IS the
        // character in focus, and menuNPC is where vanilla keeps that.
        private static void OrderAction(CommonStates who, int which)
        {
            if (who == null || _mn == null || _mn.npcMN == null || _mn.gameMN == null)
            {
                return;
            }
            // Call for Man or Yona only while Island Ex allows it; Banish never
            // (FireNPCCheck refuses the players, and the sheet never offers it)
            if (IsPlayerCharacter(who) && (which != 0 || PartnerSwitches.Refuses(who, PartnerSwitches.Call)))
            {
                return;
            }
            if (_mn.gameMN.menuNPC != who)
            {
                _mn.gameMN.menuNPC = who;
            }
            switch (which)
            {
                case 0: _mn.npcMN.WarpToPlayer(); break;
                case 1: _mn.npcMN.FireNPCButton(); break;
            }
        }

        // The Relations aspect, both. The one edge that decides what you may do
        // - theirs for you, yours for them - leads, with the verbs it unlocks;
        // then the graph, each person on the same two-band scale, the loved
        // above a rule and the hostile below it, capped; then the ledger.
    
        // ---------- WHERE THEY STAND ----------

        // D81 sends everything STANDING to Orders: where they wait, how far they
        // roam, how far they will chase. Vanilla keeps these on a panel of its own
        // (territoryPanel), and the three write NPCMove.territory, territoryRad
        // and chaseDist.
        //
        // WE DRIVE VANILLA'S OWN SETTERS rather than write the fields (D65).
        // NPCManager.SetTerritoryRadius and SetChase each read vanilla's slider,
        // resize the world circles AND write the field - so setting the slider and
        // calling them gets the preview for free and cannot drift from what
        // vanilla would have done.
        //
        // The preview is the point. A radius you cannot see is not a setting, and
        // the circles are drawn by MoveSetting, which runs only while
        // territoryPanel is active. So the panel is OPENED and hidden while these
        // rows are up (TerritoryPreview).
        // ONE slider row kind, several subjects: Arg says which. It was
        // hardcoded to the speed limit, which was fine while that was the only
        // slider on any sheet.
        private static void SetSheetSlider(Plate plate, SheetRow row, float frac)
        {
            if (plate == null || plate.Owner == null)
            {
                return;
            }
            SetStandingSlider(plate.Owner, row.Arg, frac);
        }

        private const int SliderTerritory = 1;
        private const int SliderChase = 2;

        private static void WriteStanding(List<SheetLine> lines, CommonStates who, NPCMove move)
        {
            if (move == null || _mn == null || _mn.uiMN == null
                || _mn.uiMN.territorySlider == null || _mn.uiMN.chaseSlider == null)
            {
                return;
            }
            // FOLLOW IS ONE TOGGLE, NOT TWO VERBS. Vanilla lights npcPanelState[5]
            // or [6] and never both, so the pair is already a single state wearing
            // two buttons - which is why it reads as a toggle here and pressed
            // through whichever of the two vanilla currently offers.
            lines.Add(Head(Shared.Loc.Get("orders.standing", "Where they stand"), string.Empty));
            NPCMove nm = move;
            bool following = nm != null && nm.npcType == NPCMove.NPCType.Follow;
            // Man and Yona: vanilla hides follow and goodbye for them, so the
            // toggle is drawn but cannot be pressed, and says why (GitHub #24);
            // Island Ex's Follow switch lights those buttons for them again
            bool canFollow = PartnerSwitches.Allows(who, PartnerSwitches.Follow) && !PlayedAs.Is(_mn.gameMN, who);
            lines.Add(new SheetLine
            {
                Label = Shared.Loc.Get("orders.following", "Following"), Kind = LineToggle, Arg = ToggleFollow,
                Value = following ? Shared.Loc.Get("orders.following.yes", "yes") : Shared.Loc.Get("orders.following.no", "no"), On = following,
                Enabled = canFollow, Tip = canFollow ? TipFollowing : TipFollowingPartner(who),
            });
            // a click that arms a world pointer: vanilla's own coroutine, which
            // takes the controls for the length of the pick and gives them back
            lines.Add(new SheetLine
            {
                Kind = LineActions, Enabled = !following, Arg = ActionsStanding,
                Options = new[] { Shared.Loc.Get("orders.set_place", "Set place"), Shared.Loc.Get("orders.warp_to_place", "Warp to place") }, Tips = TipStanding,
            });
            Slider ter = _mn.uiMN.territorySlider;
            Slider chase = _mn.uiMN.chaseSlider;
            lines.Add(new SheetLine
            {
                Label = Shared.Loc.Get("orders.territory", "Territory"), Kind = LineSlider, Arg = SliderTerritory, Enabled = !following,
                Tip = following ? TipTerritory + "\n" + TipPlaceWhileFollowing : TipTerritory,
                Value = move.territoryRad.ToString("0.0"),
                Value2 = Shared.Loc.Get("orders.territory.line", "how far they wander around their place"),
                Frac = Mathf.InverseLerp(ter.minValue, ter.maxValue, move.territoryRad),
            });
            lines.Add(new SheetLine
            {
                // the chase counts on from the territory's edge - the outer ring is
                // drawn at territory + chase - so its reading says "+"
                Label = Shared.Loc.Get("orders.chase_range", "Chase range"), Kind = LineSlider, Arg = SliderChase, Enabled = !following, Tip = TipChaseRange,
                Value = "+" + move.chaseDist.ToString("0.0"),
                Value2 = Shared.Loc.Get("orders.chase_range.line", "how far past that they chase an enemy, then turn back"),
                Frac = Mathf.InverseLerp(chase.minValue, chase.maxValue, move.chaseDist),
            });
            _wantTerritoryPreview = who;
        }

        // Set vanilla's slider, then call vanilla's handler. It resizes the circles
        // and writes the field; we do neither ourselves.
        private static void SetStandingSlider(CommonStates who, int which, float frac)
        {
            if (_mn == null || _mn.uiMN == null || _mn.npcMN == null || who == null)
            {
                return;
            }
            // both handlers work on gameMN.menuNPC, so the target has to BE that -
            // which it is whenever the column is showing them, and is checked here
            // rather than assumed, since a roster pick sets it and a walk-away clears it
            if (_mn.gameMN == null || !ReferenceEquals(_mn.gameMN.menuNPC, who))
            {
                return;
            }
            if (which == SliderTerritory)
            {
                Slider ter = _mn.uiMN.territorySlider;
                ter.SetValueWithoutNotify(Mathf.Lerp(ter.minValue, ter.maxValue, Mathf.Clamp01(frac)));
                _mn.npcMN.SetTerritoryRadius();
            }
            else
            {
                Slider chase = _mn.uiMN.chaseSlider;
                chase.SetValueWithoutNotify(Mathf.Lerp(chase.minValue, chase.maxValue, Mathf.Clamp01(frac)));
                _mn.npcMN.SetChase();
            }
            _nextSheetPaint = 0f;
        }

        // The two standing acts, through vanilla's own buttons.
        private const int ActionsStanding = 1;
        private const int ActionsTalkEdit = 3;

        private static void StandingAction(CommonStates who, int which)
        {
            if (_mn == null || _mn.npcMN == null || _mn.gameMN == null
                || !ReferenceEquals(_mn.gameMN.menuNPC, who))
            {
                return;
            }
            if (which == 0)
            {
                // arms the world pointer: vanilla's SetTerritoryButton, with the
                // placement factors drawn while it is up (PlaceFactors.cs)
                StartPlacing(who);
            }
            else
            {
                _mn.npcMN.WarpToTerritory();
            }
        }

        // VANILLA'S PANEL, OPEN AND HIDDEN. MoveSetting draws the point and the two
        // circles and then idles `while (menuNPC != null && territoryPanel.activeSelf)`,
        // so the panel's ACTIVE flag is the preview's lifetime. We set that flag and
        // take the panel's alpha to zero - the same trick the container grid uses -
        // rather than reimplementing SetPoint and SetCircle.
        //
        // D71 forbids SUPPRESSING a vanilla panel and eating its input. This does
        // the opposite: it opens one that would otherwise be shut, and hides only
        // the widgets we have replaced. Nothing of vanilla's is prevented from
        // running - the coroutine is the whole point.
        private static CommonStates _wantTerritoryPreview;
        private static CanvasGroup _territoryVeil;
        private static CommonStates _previewFor;

        private static void SyncTerritoryPreview(ManagersScript mn)
        {
            GameObject panel = mn != null && mn.uiMN != null ? mn.uiMN.territoryPanel : null;
            if (panel == null)
            {
                return;
            }
            // THE WANT IS STICKY, NOT PER-FRAME. It is raised by WriteOrders, which
            // runs on a REBIND - about ten times a second - while this runs every
            // frame. Clearing it here made every intervening frame see "not
            // wanted", shut the panel, and end MoveSetting; the next rebind opened
            // it again. The circles blinked at the rebind rate, and looked right only
            // while a slider was being dragged, because dragging repaints.
            //
            // So the want is dropped when the STATE says it is over - the sheet is
            // no longer Orders, or the target has changed or gone - and not merely
            // because a frame went by without a bind.
            CommonStates want = _wantTerritoryPreview;
            if (want != null && (!_focusShown || _focusAspect != Aspect.Orders
                    || !ReferenceEquals(_target as CommonStates, want)))
            {
                want = null;
                _wantTerritoryPreview = null;
            }
            if (want != null && mn.gameMN != null && ReferenceEquals(mn.gameMN.menuNPC, want))
            {
                if (_territoryVeil == null)
                {
                    _territoryVeil = panel.GetComponent<CanvasGroup>() ?? panel.AddComponent<CanvasGroup>();
                }
                _territoryVeil.alpha = 0f;
                _territoryVeil.blocksRaycasts = false;
                _territoryVeil.interactable = false;
                if (!panel.activeSelf)
                {
                    panel.SetActive(true);
                }
                // one coroutine per target: MoveSetting exits on its own when the
                // panel closes or menuNPC changes
                if (!ReferenceEquals(_previewFor, want))
                {
                    _previewFor = want;
                    mn.npcMN.StartCoroutine(mn.npcMN.MoveSetting());
                }
                return;
            }
            if (_previewFor != null)
            {
                _previewFor = null;
                if (panel.activeSelf)
                {
                    panel.SetActive(false);   // MoveSetting sees this and clears its marks
                }
            }
        }

        // ---------- THE WAITING POSE ----------

        // THERE IS NO FIXED LIST (D82 in its purest form). OrderAnimPanelVisible
        // shows a pose only when `menuNPC.anim.skeleton.Data.FindAnimation(name)`
        // finds it, so which of the fifteen exist is a property of THAT
        // CHARACTER'S SKELETON, asked per pose per target. A grid drawn from the
        // enum would offer poses the body cannot strike.
        //
        // We ask the skeleton ourselves rather than calling
        // OrderAnimPanelVisible, which would activate vanilla's panel as a side
        // effect. The ART is still vanilla's: each pose's grid child carries the
        // sprite, and the child exists in the hierarchy whether or not the panel
        // is up - so it is read by NAME, like everything else here.
        private const string PoseGridPath =
            "MainCanvas/NPCPanel/position/TerritoryPanel/SetAnim/SetAnimPanel/grid";

        internal sealed class Pose
        {
            public string Name;        // the OrderAnim name, which is the object's name
            public int Id;             // its NPCManager.OrderAnim, -1 for one the enum lacks
            public string Label;       // vanilla's own words for it, as the button was lettered
            public UnityEngine.UI.Button Button;
        }

        private static readonly List<Pose> _poses = new List<Pose>();
        private static CommonStates _posesFor;

        // READ VANILLA'S GRID, not the enum. The first attempt walked
        // NPCManager.OrderAnim's fifteen names and looked each one up; the grid
        // actually holds THREE objects - None, A_walk and A_attack - so twelve of
        // them resolved to nothing. The enum is what the game COULD have; the grid
        // is what it built. Same mistake as keying a glyph on an index.
        //
        // They are WORD buttons, not icons: each child carries a label, and the
        // Image on the button is its plank. So they are drawn as words, and the
        // press goes through the child's own Button rather than through
        // OrderAnimSetButton with an id we worked out ourselves.
        //
        // Vanilla's skeleton test is still applied, because the grid is shared
        // between characters and its children are shown or hidden per target:
        // a pose exists for THIS body only if the skeleton has the animation.
        private static void ReadPoses(CommonStates who)
        {
            if (ReferenceEquals(_posesFor, who))
            {
                return;
            }
            _poses.Clear();
            _posesFor = who;
            if (who == null || _mn == null)
            {
                return;
            }
            GameObject stat = GameObject.Find("StaticGroup");
            Transform grid = stat != null ? stat.transform.Find(PoseGridPath) : null;
            if (grid == null)
            {
                return;
            }
            for (int i = 0; i < grid.childCount; i++)
            {
                Transform t = grid.GetChild(i);
                bool has = t.name == "None";
                if (!has)
                {
                    try
                    {
                        has = who.anim != null && who.anim.skeleton != null
                            && who.anim.skeleton.Data.FindAnimation(t.name) != null;
                    }
                    catch (System.Exception) { has = false; }
                }
                if (!has)
                {
                    continue;
                }
                var text = t.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
                int id = System.Enum.IsDefined(typeof(NPCManager.OrderAnim), t.name)
                    ? (int)System.Enum.Parse(typeof(NPCManager.OrderAnim), t.name) : -1;
                _poses.Add(new Pose
                {
                    Name = t.name,
                    Id = id,
                    Label = text != null && !string.IsNullOrEmpty(text.text) ? text.text : t.name,
                    Button = t.GetComponent<UnityEngine.UI.Button>(),
                });
            }
        }

        private const int DropPose = 2;

        private static void WritePoses(List<SheetLine> lines, CommonStates who, NPCMove move)
        {
            ReadPoses(who);
            if (_poses.Count == 0 || move == null)
            {
                return;
            }
            // A DROPDOWN, NOT A GRID: a grid is a huge amount of buttons taking up
            // half the space of the window for a choice that is infrequently used,
            // so it belongs in something that pops up on demand.
            //
            // No new kit is needed: a dropdown IS that popup, it is already the
            // idiom for Combat and Job two rows above, and its open list lives on
            // the root above every plate it may fall over. A row of planks spends
            // the sheet's height on a choice that is made once and then read never;
            // one line spends a line.
            string current = move.orderAnim.ToString();
            var labels = new string[_poses.Count];
            int mark = 0;
            // the words read now, not off the buttons: vanilla letters them once, at
            // the scene's start, and a language switch never reaches them (Forgejo #92);
            // ours in a language the game has no text for (Forgejo #110)
            TextManager tm = GameWords.Text(_mn);
            string[] names = tm != null ? tm.orderAnimName : null;
            bool lacking = GameWords.Lacking;
            for (int i = 0; i < _poses.Count; i++)
            {
                int id = _poses[i].Id;
                labels[i] = (lacking ? ControlWords.Pose(id) : null)
                    ?? (names != null && id >= 0 && id < names.Length && !string.IsNullOrEmpty(names[id])
                        ? names[id] : _poses[i].Label);
                if (_poses[i].Name == current) { mark = i; }
            }
            lines.Add(new SheetLine
            {
                Label = Shared.Loc.Get("orders.waiting_pose", "Waiting pose"), Kind = LineDropdown, Arg = DropPose,
                Options = labels, Index = mark, Enabled = true, Tip = TipWaitingPose,
            });
            // ORIENTATION, AND THE COUPLING VANILLA'S LAYOUT HIDES: fixedRot is
            // applied only when `territoryRad == 0 && OnTerritory()`, so on anyone
            // with a territory the control writes a field that nothing reads. It is
            // drawn dim there rather than hidden, because the setting IS stored and
            // will take effect the moment the territory goes to zero.
            // VANILLA MARKS THE SET ORIENTATION and so must we: OrderAnimPanelVisible
            // colours one of the two off fixedRot, which is how you can tell the
            // press did anything at all. Without the mark the row looks inert even
            // when it worked.
            //
            // WHEN IT BITES is narrower than it looks. Idle() honours fixedRot only
            // under `territoryRad == 0 && tmpEnemy == null && npcType != Follow &&
            // OnTerritory()`, and OnTerritory is within 0.05 UNITS of the exact
            // territory point - standing on the spot, not near it. So a follower,
            // anyone with a radius, anyone in a fight, and anyone merely walking
            // back will not turn. The setting is stored regardless and applies the
            // moment they settle, which is why the row is drawn dim rather than
            // hidden.
            bool bites = move.territoryRad == 0f && move.npcType != NPCMove.NPCType.Follow;
            lines.Add(new SheetLine
            {
                Kind = LineActions, Arg = ActionsRot, Enabled = bites,
                Index = move.fixedRot == -1 ? 0 : move.fixedRot == 1 ? 1 : -1,
                Options = new[] { Shared.Loc.Get("orders.face_left", "Face left"), Shared.Loc.Get("orders.face_right", "Face right") }, Tips = new[] { TipFacing, TipFacing },
            });
        }

        private const int ActionsRot = 2;

        // Vanilla's own button, including its clear-on-repress rule: pressing the
        // orientation already set puts it back to none (SetNPCRotButton).
        private static void RotAction(CommonStates who, int which)
        {
            if (_mn == null || _mn.uiMN == null || _mn.gameMN == null
                || !ReferenceEquals(_mn.gameMN.menuNPC, who))
            {
                return;
            }
            _mn.uiMN.SetNPCRotButton(which == 0 ? -1 : 1);
        }

        private static void PosePress(CommonStates who, int index)
        {
            if (_mn == null || _mn.gameMN == null
                || !ReferenceEquals(_mn.gameMN.menuNPC, who)
                || index < 0 || index >= _poses.Count)
            {
                return;
            }
            Pose p = _poses[index];
            if (p.Button != null)
            {
                p.Button.onClick.Invoke();   // vanilla's own handler (D65)
            }
            _forceRefresh = true;
            _nextRefresh = 0f;
        }

        // Pressed through whichever of vanilla's two buttons is live, so its
        // handler runs and the follower list is kept by the game rather than by us.
        private const int ToggleFollow = 90;

        // EDIT DIALOGUE ONLY WHERE VANILLA'S NPC MENU OFFERS IT, as before Forgejo
        // #230: its `talkedit` button is lit once a TalkEdit component exists, i.e.
        // for someone whose lines have already been written (UIManager:1629). #230
        // drew the line for everyone, the way vanilla's status tab reaches the
        // editor, but the row pushed the sheet past its height into scrolling, so it
        // came back off while it is decided whether custom dialogue
        // belongs in Island UI at all. Read rather than predicted (D65): a roster
        // pick may not see the button, and fails the safe way, with no line.
        private static string TalkEditLabel(CommonStates who)
        {
            if (who == null || _mn == null)
            {
                return null;
            }
            TargetVerbs.ReadIncludingElsewhere(_mn, who);
            var live = TargetVerbs.Current;
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Name == "talkedit")
                {
                    return Shared.Loc.Get("orders.edit_dialogue", "Edit dialogue");
                }
            }
            return null;
        }

        // What the status panel's tab does, for this character: vanilla's own editor,
        // its state the game's. StatusChange returns early unless the panel is up OR
        // its state is 4, and StatusPanelChange sets 4 before it asks (and puts the
        // tab back after), so the panel need not be open. It reads menuNPC, and falls
        // back to the player without one - so the focus is set first.
        private static void TalkEditPress(CommonStates who)
        {
            if (who == null || _mn == null || _mn.gameMN == null || _mn.uiMN == null
                || _mn.uiMN.talkEditPanel == null || _mn.uiMN.talkEditPanel.activeSelf)
            {
                return;
            }
            _mn.gameMN.menuNPC = who;
            _mn.uiMN.StatusPanelChange(4);
        }

        // ESCAPE OVER THE EDITOR IS THE EDITOR'S. Asked before the untarget (D150):
        // that one ended the target under the open editor, and with it menuNPC, so
        // the editor went on writing to whoever GetMenuNPC falls back to - you. A
        // line being typed keeps the key (the field's own Escape); otherwise the
        // editor closes as its X does, and its coroutine gives control back.
        internal static bool EscapeClosesTalkEdit()
        {
            GameObject panel = _mn != null && _mn.uiMN != null ? _mn.uiMN.talkEditPanel : null;
            if (panel == null || !panel.activeSelf || !Input.GetKeyDown(KeyCode.Escape))
            {
                return false;
            }
            TMP_InputField[] fields = _mn.uiMN.serifInput;
            for (int i = 0; fields != null && i < fields.Length; i++)
            {
                if (fields[i] != null && fields[i].isFocused)
                {
                    return true;
                }
            }
            panel.SetActive(false);
            return true;
        }

        private static void ToggleFollowing(CommonStates who)
        {
            if (who == null || _mn == null || PartnerSwitches.Refuses(who, PartnerSwitches.Follow))
            {
                return;
            }
            TargetVerbs.ReadIncludingElsewhere(_mn, who);
            var live = TargetVerbs.Current;
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i].Name == "follow" || live[i].Name == "goodbye")
                {
                    PressVerb(who, live[i]);
                    break;
                }
            }
            _forceRefresh = true;
            _nextRefresh = 0f;
        }
}
}
