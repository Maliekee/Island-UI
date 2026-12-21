namespace IslandUI
{
    // WHO "YOU" ARE: THE CHARACTER BEING PLAYED, NOT ALWAYS THE HERO. The beta
    // (26642668) lets you take control of a friend - Reika, Nami, Takumi - and does
    // it by rebinding GameManager.player and pMove to her (GameManager.cs:6738,
    // CommitControlledCharacter :7971). The hero is parked as an NPC meanwhile, and
    // playerCommons[selectPlayer] still names the hero: it no longer means "you".
    // The game's own HUD reads CurrentPlayer (player.GetComponent<CommonStates>()),
    // so this does too.
    //
    // TWO GAME BUILDS: CurrentPlayer and IsControlledNpc are the beta's; the normal
    // game has neither, and nobody but a hero is ever played there. Both are reached
    // through Shared.GameCompat, never named directly (the build checks it).
    internal static class PlayedAs
    {
        // the character you play right now: the hero, or the friend you took over
        internal static CommonStates Of(GameManager gm)
        {
            return Shared.GameCompat.Played(gm);
        }

        internal static bool Is(GameManager gm, CommonStates who)
        {
            return Shared.GameCompat.IsPlayed(gm, who);
        }

        // a friend you are playing in place of the hero (the beta only)
        internal static bool IsControlledNpc(GameManager gm, CommonStates who)
        {
            return Shared.GameCompat.IsControlledNpc(gm, who);
        }

        // you play a friend right now
        internal static bool PlayingFriend(GameManager gm)
        {
            return IsControlledNpc(gm, Of(gm));
        }
    }
}
