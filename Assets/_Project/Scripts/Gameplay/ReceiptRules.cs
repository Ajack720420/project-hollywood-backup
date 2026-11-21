using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum ReceiptState : byte { Hidden = 0, Available = 1, Carried = 2, Leaked = 3, Shredded = 4 }

    // The evidence objective: the guests are undercover at Diddy's party and he has jammed every signal on the block. They
    // photograph evidence of his crimes on their phones, send the photos at the Feds' uplinks (the "tip lines" in code),
    // and once enough are in the Feds raid a gate. The code still says "receipt" for a piece of evidence; players never see
    // the word (new players went looking for paper receipts). Match-local tuning only; nothing here is saved progression.
    public static class ReceiptRules
    {
        public const int MaxReceipts = 8;
        public const float PickupRange = 3f, UploadRange = 2.6f;   // (3 m since the evidence got big: from its far side you're further off)

        // ------------------------------------------------------------ photo evidence (2026-11-02)
        /// <summary>Photos a phone holds before they must be sent.</summary>
        public const int MaxPhotos = 3;
        /// <summary>Lining up a photo takes a moment within PickupRange of the evidence; a hit, a shout or walking off spoils it.</summary>
        public const float PhotoSeconds = 1.5f;
        /// <summary>The camera flash: the AI Diddy notices one this far off with a clear line to it (a player sees the light).</summary>
        public const float FlashSeenRange = 24f;

        /// <summary>
        /// Nerves: every unsent photo makes a guest more nervous, and nerves slow them down. One photo (5.5 m/s) still just
        /// outruns Diddy's 5.25 m/s sprint; two (5.1) don't; a full phone (4.7) is a real gamble.
        /// </summary>
        public static float NervesSpeedFactor(int photos) => photos <= 0 ? 1f : photos == 1 ? .92f : photos == 2 ? .85f : .78f;

        /// <summary>0 (calm) to 1 (a full phone): drives the NERVES meter and its shake.</summary>
        public static float Nerves(int photos) => Mathf.Clamp01(photos / (float)MaxPhotos);

        /// <summary>A heartbeat of their own (felt even with Diddy nowhere near): faint with one photo, pounding with three.</summary>
        public static float NervesHeartbeat(int photos) => photos <= 0 ? 0f : .1f + .1f * Mathf.Min(photos, MaxPhotos);

        /// <summary>Sending takes 3 s, and 1.5 s more for each extra photo: stacking saves trips but means standing there longer.</summary>
        public static float UploadSecondsFor(int photos) => 3f + 1.5f * (Mathf.Clamp(photos, 1, MaxPhotos) - 1);

        /// <summary>
        /// Bots with a photo on the phone: snap a second one first only when it's close and well short of the uplink
        /// (they never stack a third: a full phone is a human's gamble).
        /// </summary>
        public static bool AnotherPhotoFirst(int photos, float toEvidence, float toUplink) =>
            photos == 1 && toEvidence <= 25f && toEvidence < toUplink * .5f;
        public const float FirstRingMinSeconds = 10f, FirstRingMaxSeconds = 14f;
        public const float RepeatRingMinSeconds = 22f, RepeatRingMaxSeconds = 28f, PassiveRingGapSeconds = 5f;
        public const float RingHearingRange = 26f, RingPingSeconds = 2.4f;
        // Shut in a closet, a burner's ring only carries this far: hiding with a receipt is a gamble, not a giveaway.
        public const float MuffledRingRange = 9f;
        public const float ShredRespawnSeconds = 22f;
        public const float RaidFuseSeconds = 6f, RaidEscapeWindowSeconds = 120f;
        public const float EscapeRadius = 4.2f;
        // Slipping past the Feds' cordon takes a moment at the gate; a hit or his shout sends you back to the start of it.
        // (1.2 s since the slip traps: with them Diddy won 7 of 10 bot matches across both maps, mostly at the gate.)
        public const float EscapeSeconds = 1.2f;
        // Once enough guests are out to win, whoever's left has this long before the party's over.
        public const float LastCallSeconds = 20f;
        // The open gate is a Feds cordon: Diddy can't hold it. Inside CordonRadius of the gate or the way out for more than
        // CordonGraceSeconds (time to follow someone in) and the Feds shove him back to the edge and tase him briefly.
        public const float CordonRadius = 9f, CordonGraceSeconds = 1.2f, CordonStunSeconds = 2f;
        /// <summary>The guests hear which gate the Feds hit straight away; Diddy is tipped off this much later.</summary>
        // 8 s: he hears just after the gate blows (RaidFuseSeconds 6). The gate already goes down far from him and he can't
        // camp it, so a longer wait was too generous (neighbouring gates are only ~20 s apart at his sprint).
        public const float DiddyTipOffSeconds = 8f;
        /// <summary>Gates whose nearest player is within this much of the best one count as just as good (some variety).</summary>
        public const float GateChoiceSlack = 6f;

        /// <summary>
        /// The gate the Feds hit: a safe distance from everyone. Each gate is scored by its nearest living player (a guest
        /// or Diddy, flat distance); the best few (within GateChoiceSlack of the top score) are picked from at random, so
        /// nobody starts on top of the way out and it isn't always the same one. `roll` is in [0, 1).
        /// </summary>
        public static int PickRaidGate(IList<Vector3> gates, IList<Vector3> players, float roll)
        {
            if (gates == null || gates.Count == 0) return -1;
            var score = new float[gates.Count]; float best = float.MinValue;
            for (int g = 0; g < gates.Count; g++)
            {
                float nearest = float.MaxValue;
                if (players != null) foreach (var p in players) nearest = Mathf.Min(nearest, new Vector2(p.x - gates[g].x, p.z - gates[g].z).magnitude);
                score[g] = nearest; best = Mathf.Max(best, nearest);
            }
            var good = new List<int>();
            for (int g = 0; g < gates.Count; g++) if (score[g] >= best - GateChoiceSlack) good.Add(g);
            return good[Mathf.Clamp((int)(roll * good.Count), 0, good.Count - 1)];
        }
        /// <summary>Where Diddy can wait for the gate runners: on the way in, just outside the Feds' cordon (measured from the
        /// way out, which is further in than the gate, so the post is clear of the cordon's edge).</summary>
        public static Vector3 CordonPost(Vector3 gate, Vector3 escapePoint, float extra = 2.5f)
        {
            Vector3 inward = escapePoint - gate; inward.y = 0f;
            if (inward.sqrMagnitude < .01f) inward = -gate; inward.y = 0f;
            return escapePoint + inward.normalized * (CordonRadius + extra);
        }
        // During the raid only a guest this close to the way out is worth Diddy leaving the gate for.
        public const float RaidChaseRadius = 14f;

        /// <summary>Which side of the map a gate is on, for the HUD and the announcements.</summary>
        public static string GateSide(Vector3 gate) =>
            Mathf.Abs(gate.x) >= Mathf.Abs(gate.z) ? (gate.x < 0f ? "WEST" : "EAST") : (gate.z < 0f ? "SOUTH" : "NORTH");

        // A second team: Diddy holding the open gate's approach (within SecondTeamWatchRadius of the way out for
        // SecondTeamCampSeconds in all; time away wears it down at half speed) makes the Feds blow another gate, the one
        // furthest from him. Everyone, Diddy included, hears which at once. If he doesn't camp, there is only ever one gate.
        public const float SecondTeamWatchRadius = 28f, SecondTeamCampSeconds = 12f;
        /// <summary>When the second gate blows, the escape window is topped up to at least this.</summary>
        public const float SecondGateWindowSeconds = 45f;

        public static float CampProgress(float progress, bool near, float dt) => near ? progress + dt : Mathf.Max(0f, progress - dt * .5f);

        /// <summary>The gate the second team blows: the one furthest from Diddy, never the open one. -1 if there is no other.</summary>
        public static int PickSecondGate(IList<Vector3> gates, Vector3 open, Vector3 diddy)
        {
            int best = -1; float bestDistance = -1f;
            for (int g = 0; gates != null && g < gates.Count; g++)
            {
                if (Flat(gates[g], open) < 1f) continue;
                float distance = Flat(gates[g], diddy);
                if (distance > bestDistance) { bestDistance = distance; best = g; }
            }
            return best;
        }

        /// <summary>A guest's race to a way out: how much further they have to go than Diddy (lower is better; below 0
        /// they get there first).</summary>
        public static float ExitRace(Vector3 guest, Vector3 diddy, Vector3 exit) => Flat(guest, exit) - Flat(diddy, exit);
        /// <summary>A guest keeps running for the way out they chose unless another beats it by this much.</summary>
        public const float ExitSwitchMargin = 10f;
        public const float FrenzySpeedFactor = 1.12f;
        public const float ShoutRange = 9f, ShoutCooldown = 22f, ShookSeconds = 2.6f, ShookSpeedFactor = .6f;

        // Two receipts more than the starting guest count: a team effort that keeps the party busy long enough for Diddy.
        public static int Required(int survivorsAtStart) => Mathf.Clamp(survivorsAtStart + 1, 3, 5);
        public static int Spawned(int required) => Mathf.Min(MaxReceipts, required + 2);

        // The guests win only if at least half the party gets through the raided gate: one runner slipping out while the
        // rest are caught or trapped is Diddy's night.
        public const float EscapeShareToWin = .5f;
        public static int EscapesToWin(int guestsAtStart) => Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1, guestsAtStart) * EscapeShareToWin));
        public static bool GuestsGotOut(int escaped, int guestsAtStart) => escaped >= EscapesToWin(guestsAtStart);

        // Receipts start away from where guests spawn and from the tip lines, and turn up a few at a time: every leak is
        // a trip across the block, and Diddy is on the street long before the guests could have them all.
        public const float MinSpawnGap = 20f, MinTipLineGap = 22f;
        public const int StartingReceipts = 2;
        // 48 s (was 24) since the 8-minute rounds: the leak race sets how long most matches last, so it doubled with them.
        public const float ReleaseIntervalSeconds = 48f;

        public static int ReleasedBy(float elapsed, int spawned) =>
            Mathf.Clamp(StartingReceipts + Mathf.FloorToInt(Mathf.Max(0f, elapsed) / ReleaseIntervalSeconds), 0, spawned);

        /// <summary>
        /// Far enough from every guest spawn and both payphones, and from Diddy when the map asks for it
        /// (<paramref name="diddyGap"/>, MapLandmarks.Map.receiptDiddyGap). <paramref name="strictness"/> below 1 shrinks
        /// the gaps for maps too small to honour them in full.
        /// </summary>
        public static bool FarEnough(Vector3 position, IEnumerable<Vector3> spawns, Vector3 tipA, Vector3 tipB, float strictness = 1f,
            Vector3? diddy = null, float diddyGap = 0f)
        {
            float spawnGap = MinSpawnGap * strictness, phoneGap = MinTipLineGap * strictness;
            if (Flat(position, tipA) < phoneGap || Flat(position, tipB) < phoneGap) return false;
            if (diddy.HasValue && diddyGap > 0f && Flat(position, diddy.Value) < diddyGap * strictness) return false;
            if (spawns != null) foreach (var spawn in spawns) if (Flat(position, spawn) < spawnGap) return false;
            return true;
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        // The evidence: big parody set pieces, each its own 3D model (EvidenceModels) staged beside its spot on the floor.
        public static readonly string[] ItemNames =
        {
            "PALLET OF BABY OIL", "PHARMACY BILL", "HALLWAY CAM TAPES", "MOUNTAIN OF NDAs",
            "CART OF BURNERS", "WHITE PARTY GUEST LIST", "360 DEAL WHEEL", "TAX STUFF SERVER"
        };

        // One line of satire under the name: on the floating tag over the prop and on the card when you grab it.
        public static readonly string[] ItemCaptions =
        {
            "A thousand bottles. For one \"party\".",
            "Wal-Debt Pharmacy. Eleven feet long. Itemized.",
            "Hotel security. Somebody wrote DO NOT ERASE.",
            "Signed by every guest. Twice.",
            "New new phone. Who dis?",
            "All white. Every name blacked out.",
            "Spin to win. Artist's share: 0%.",
            "Folder: \"tax stuff (NOT tax stuff)\"."
        };

        public static string ItemName(int index) => ItemNames[Mathf.Abs(index) % ItemNames.Length];
        public static string ItemCaption(int index) => ItemCaptions[Mathf.Abs(index) % ItemCaptions.Length];

        public static readonly string[] EliminationLines =
        {
            "{0} signed a 360 deal. Diddy owns their masters now.",
            "{0} got remixed.",
            "{0} has been added to Da Band. Permanently.",
            "{0} got sent to Brooklyn for cheesecake. On foot.",
            "{0} got ad-libbed out of existence.",
            "{0}'s royalties have been redirected.",
            "{0} is a background dancer in the next video now.",
            "{0} took that. They took that.",
            "{0} got hit with the 'Bad Boy for life' clause."
        };

        public static readonly string[] EscapeLines =
        {
            "{0} ESCAPED and is already on the phone with TMZ.",
            "{0} ESCAPED. Witness protection unlocked.",
            "{0} ESCAPED and is writing a tell-all book.",
            "{0} ESCAPED. The podcast drops Tuesday."
        };

        public static readonly string[] LeakLines =
        {
            "{0} LEAKED the {1}!",
            "{0} sent the {1} to the Feds!",
            "{0} just uploaded the {1}. It's trending.",
            "{0} snitched with the {1}!"
        };

        /// <summary>The feed line when a guest's photos go through: "NIA UPLOADED 2 PHOTOS! 4/5."</summary>
        public static string SentLine(string who, int photos, string firstItem, int sent, int required)
        {
            string what = photos == 1 ? $"UPLOADED A PHOTO OF THE {firstItem}!" : $"UPLOADED {photos} PHOTOS!";
            string next = sent == required - 1 ? " ONE MORE OPENS A GATE!" : "";
            return $"{who} {what} {sent}/{required}.{next}";
        }

        public static readonly string[] ShoutLines = { "TAKE THAT!", "TAKE THAT, TAKE THAT!", "CAN'T STOP!", "BAD BOY!", "LET'S GO!" };

        public static string Pick(string[] lines, int seed) => lines[Mathf.Abs(seed) % lines.Length];
    }
}
