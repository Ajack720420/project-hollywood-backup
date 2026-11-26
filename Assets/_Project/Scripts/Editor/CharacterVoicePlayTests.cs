#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Character voice lines in a real hosted match (NetworkPlayerCharacter.VoiceLines). Stand-in takes are slipped into
        // the voice bank; the real game code then has to decide each line where it happens, send it to every peer, and
        // play it from the right character: Diddy spots a guest, is stunned, loses them, kills them; the guest is hit,
        // trips and dies. A line with no takes (Scared here) is still decided but plays nothing.
        [UnityTest]
        public IEnumerator CharacterVoicesSpeakAfterWhatHappensInARealMatch()
        {
            var clips = new List<AudioClip>();
            AudioClip[] Takes(string label)
            {
                var made = new AudioClip[2];
                for (int i = 0; i < made.Length; i++)
                {
                    made[i] = AudioClip.Create($"{label}_{i}", 4410, 1, 44100, false);
                    made[i].SetData(new float[4410], 0);
                    clips.Add(made[i]);
                }
                return made;
            }
            foreach (var line in new[] { VoiceLine.Spotted, VoiceLine.Stunned, VoiceLine.LostThem, VoiceLine.Kill })
                VoiceBank.Override(VoiceLineRules.Folder(VoiceSpeaker.Diddy, null, line), Takes("Diddy" + line));
            foreach (var line in new[] { VoiceLine.Hurt, VoiceLine.Trip, VoiceLine.Death, VoiceLine.GotAway })
                VoiceBank.Override(VoiceLineRules.Folder(VoiceSpeaker.Guest, VoiceLineRules.DefaultGuest, line), Takes("Guest" + line));

            var decided = new List<(NetworkPlayerCharacter who, VoiceLine line, int takes)>();
            var played = new List<(CharacterVoice voice, VoiceLine line, AudioClip clip)>();
            void OnDecided(NetworkPlayerCharacter who, VoiceLine line, int takes) => decided.Add((who, line, takes));
            void OnPlayed(CharacterVoice voice, VoiceLine line, AudioClip clip) => played.Add((voice, line, clip));
            int Decided(NetworkPlayerCharacter who, VoiceLine line) => decided.Count(d => d.who == who && d.line == line);
            bool Played(NetworkPlayerCharacter who, VoiceLine line, string label) => played.Any(p => p.line == line &&
                p.voice != null && p.voice.Follows == who.transform && p.clip != null && p.clip.name.StartsWith(label));
            NetworkPlayerCharacter.VoiceLineDecided += OnDecided;
            CharacterVoice.Played += OnPlayed;
            NetworkPlayerCharacter.VoiceRollOverride = () => 0f;   // every line's odds come up
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7903, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out");
                Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                hunter.SetLobbyReadyRpc(true);
                var survivor = match.SpawnBotSurvivorServer();
                survivor.GetComponent<SurvivorTactics>().enabled = false;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
                Assert.AreEqual(PlayerRole.Survivor, survivor.Role.Value);

                // Diddy sees a guest right in front of him: he calls them out, and every peer hears it from his head.
                Vector3 spot = FindOpenSpot(hunter.transform.position, out _);
                hunter.TeleportServer(spot, 0f);
                survivor.TeleportServer(spot + Vector3.forward * 2f, 180f);
                yield return Until(() => Decided(hunter, VoiceLine.Spotted) > 0, "Diddy should call out a guest he has in sight", 8);
                yield return Until(() => Played(hunter, VoiceLine.Spotted, "DiddySpotted"), "Everyone should hear Diddy's spotted line", 4);
                yield return Until(() => Decided(survivor, VoiceLine.Scared) > 0, "The guest should gasp as the chase starts", 4);
                Assert.IsTrue(decided.Where(d => d.who == survivor && d.line == VoiceLine.Scared).All(d => d.takes == 0));
                Assert.IsFalse(played.Any(p => p.line == VoiceLine.Scared), "a line with no takes yet plays nothing");

                // Stunned: he cries out once (a second stun straight after is inside the cooldown). Stunned, he can't see
                // them, so the chase cools off and ends with the guest still out there: he says he lost them. (At full heat
                // the cool-down alone outlasts VoiceLineRules.MinChaseSeconds, so it counts as a real chase.)
                yield return Until(() => survivor.ChaseHeatServer >= .95f, "The chase should heat up while he looks at them", 6);
                hunter.ApplyStunServer(7f);
                hunter.ApplyStunServer(7f);
                yield return Until(() => Played(hunter, VoiceLine.Stunned, "DiddyStunned"), "A stunned Diddy should cry out", 4);
                Assert.AreEqual(1, Decided(hunter, VoiceLine.Stunned), "the stun line has a cooldown");
                yield return Until(() => Decided(hunter, VoiceLine.LostThem) > 0, "Diddy should say something once the guest gets away", 12);
                yield return Until(() => Played(hunter, VoiceLine.LostThem, "DiddyLostThem"), "Everyone should hear the lost line", 4);
                yield return Until(() => Played(survivor, VoiceLine.GotAway, "GuestGotAway"), "The guest breathes out", 4);
                yield return Until(() => !hunter.IsStunned.Value, "The stun did not wear off", 10);

                // The guest is hit, slips over, and is finished: pain, a trip, a death scream, and Diddy's kill line.
                survivor.ApplyDamageServer(10, hunter.OwnerClientId);
                yield return Until(() => Played(survivor, VoiceLine.Hurt, "GuestHurt"), "A hit guest should cry out", 4);
                float wait = Time.realtimeSinceStartup + .3f;
                while (Time.realtimeSinceStartup < wait) yield return null;
                Assert.IsTrue(survivor.TryKnockdownServer(MechanicsRules.SlipKnockdown), "the guest should go down on the oil");
                yield return Until(() => Played(survivor, VoiceLine.Trip, "GuestTrip"), "A guest who slips should yell", 4);
                wait = Time.realtimeSinceStartup + .3f;
                while (Time.realtimeSinceStartup < wait) yield return null;
                survivor.ApplyDamageServer(999, hunter.OwnerClientId);
                yield return Until(() => Played(survivor, VoiceLine.Death, "GuestDeath"), "A guest out of the game should scream", 4);
                yield return Until(() => Played(hunter, VoiceLine.Kill, "DiddyKill"), "Diddy should say something when he gets someone", 4);
                Debug.Log("[CharacterVoice] lines: " + string.Join(", ", played.Select(p => $"{p.line}={p.clip.name}")));
            }
            finally
            {
                NetworkPlayerCharacter.VoiceRollOverride = null;
                NetworkPlayerCharacter.VoiceLineDecided -= OnDecided;
                CharacterVoice.Played -= OnPlayed;
                VoiceBank.ClearOverrides();
                foreach (var clip in clips) if (clip != null) Object.Destroy(clip);
            }
        }
    }
}
#endif
