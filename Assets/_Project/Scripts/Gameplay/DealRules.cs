using System;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Where a guest stands in the 360 Deal: on their feet, down on the floor, over Diddy's arms, or at a signing table.</summary>
    public enum DealStage : byte { None, Downed, Carried, Tabled }

    /// <summary>
    /// A guest's replicated 360 Deal state. <c>other</c> is the carrier's NetworkObjectId while carried and the table
    /// index while tabled; <c>since</c> is when this stage began and <c>deadline</c> when it runs out (back on your feet
    /// when downed, wriggled free when carried, signed when tabled), both in server presentation time. <c>risen</c> is
    /// when they last got back up off the floor, for the get-up animation.
    /// </summary>
    public struct DealState : INetworkSerializable, IEquatable<DealState>
    {
        public DealStage stage;
        public byte strikes;
        public ulong other;
        public double since, deadline, risen;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref stage); serializer.SerializeValue(ref strikes); serializer.SerializeValue(ref other);
            serializer.SerializeValue(ref since); serializer.SerializeValue(ref deadline); serializer.SerializeValue(ref risen);
        }
        public bool Equals(DealState o) => stage == o.stage && strikes == o.strikes && other == o.other && since == o.since && deadline == o.deadline && risen == o.risen;
    }

    /// <summary>A signing table: where it stands, which way the chair faces, what the HUD calls it, and who is sitting at it.</summary>
    public struct DealTableSlot : INetworkSerializable, IEquatable<DealTableSlot>
    {
        public Vector3 position;
        public float yaw;
        public byte label;
        public ulong occupant;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref position); serializer.SerializeValue(ref yaw); serializer.SerializeValue(ref label); serializer.SerializeValue(ref occupant);
        }
        public bool Equals(DealTableSlot o) => position == o.position && yaw == o.yaw && label == o.label && occupant == o.occupant;
    }

    /// <summary>
    /// The 360 Deal. Diddy's axe no longer finishes a guest: the hit that would have eliminated them puts them on the
    /// floor. He has to pick them up, carry them to one of the signing tables around the estate and sit them down, and
    /// a contract starts counting down. Another guest can tear it up and get them out; a guest brought back to a table a
    /// second time signs on the spot. Left on the floor, a guest gets back up on their own; a teammate kneeling beside
    /// them is quicker. Any stun on Diddy while he carries someone drops them back on their feet, and they wriggle free
    /// if he takes too long. If no guest is left on their feet, every open contract is signed and the night is his.
    /// </summary>
    public static class DealRules
    {
        public const ulong NoOne = ulong.MaxValue;

        // Down: they fall (the forward death fall, cut short), then crawl.
        public const float FallSeconds = 1.6f, CrawlSpeed = .55f, DownedHeight = .6f;
        public const float SelfRecoverSeconds = 35f, HelpUpSeconds = 3f, HelpRange = 1.7f, GetUpSeconds = 1.2f;
        public const float RiseGraceSeconds = GetUpSeconds + 1f;   // after getting up, a lethal swing leaves them on 1 health instead

        // Diddy picking them up and carrying them.
        public const float PickUpRange = 1.9f, PickUpSeconds = .9f, CarrySpeedFactor = .88f, WriggleFreeSeconds = 16f;
        public const float WriggleBoost = .6f;          // extra seconds of progress per second they struggle (holding a direction)
        public const float WriggleStunSeconds = 2.5f;   // he staggers when they kick free
        public const float DropStunSeconds = 1.5f;       // the guest he drops is free; he is not long behind

        // The tables.
        public const float TableRange = 2.6f, SignSeconds = 45f, LastStrikeSignSeconds = 4f, FreeSeconds = 2.5f, FreeRange = 2.2f;
        public const int StrikesToSign = 2;
        public const int RescuedHealth = 50;
        public const float ChairBack = .55f;             // the chair stands this far behind the desk's centre

        public static float DownedSpeedFactor(float walkSpeed) => walkSpeed > .01f ? CrawlSpeed / walkSpeed : 0f;

        /// <summary>How long the contract runs for a guest sat down with <paramref name="strikes"/> earlier signings already on them.</summary>
        public static float ContractSeconds(int strikesBefore) => strikesBefore + 1 >= StrikesToSign ? LastStrikeSignSeconds : SignSeconds;

        /// <summary>Carried-time progress for one tick: time passes anyway, struggling speeds it up.</summary>
        public static float WriggleStep(float dt, bool struggling) => dt * (1f + (struggling ? WriggleBoost : 0f));

        /// <summary>The chair a tabled guest sits in, in front of the desk at <paramref name="table"/> facing along <paramref name="yaw"/>.</summary>
        public static Vector3 ChairPoint(Vector3 table, float yaw) => table - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ChairBack;

        /// <summary>Where Diddy holds a carried guest's feet point (their root), relative to him: in his arms, at his chest.</summary>
        public static Vector3 CarryOffset => new Vector3(.08f, .62f, .38f);


        // Signing tables around the estate: floor points with the desk and chair clear of every prop and both sides on the
        // navmesh (found by the DealCapture survey; each is checked against the navmesh again at match start). Yaw is the
        // way the seated guest faces, across the desk toward whoever comes for them.
        public static readonly (string label, Vector3 position, float yaw)[] Tables =
        {
            ("THE MANSION OFFICE", new Vector3(8.35f, 5.21f, 115.38f), 180f),
            ("THE CLUB VIP BOOTH", new Vector3(16.75f, -6.21f, 151f), 180f),
            ("THE ARCADE", new Vector3(-24.75f, .23f, 107.3f), 90f),
            ("THE POOL CABANA", new Vector3(54.35f, -.03f, 103.63f), 270f),
            ("WAL-DEBT SECURITY", new Vector3(84f, .02f, -38f), 0f),
            ("COMBOVER BACK OFFICE", new Vector3(74.38f, .04f, 21.65f), 270f),
            ("THE BLOCK PARTY", new Vector3(0f, .08f, 0f), 0f),
            ("THE FORECOURT FOUNTAIN", new Vector3(-6.75f, -.03f, 76.53f), 90f),
            ("THE WEST LAWN", new Vector3(-36f, .01f, 128f), 90f),
        };

        public static string TableLabel(int index) => index >= 0 && index < Tables.Length ? Tables[index].label : "A SIGNING TABLE";

        // Announcements.
        public static readonly string[] DownLines =
        {
            "{0} IS DOWN. DIDDY'S GOING FOR THE PAPERWORK.",
            "{0} HIT THE FLOOR. SOMEBODY GET THEM UP.",
            "{0} IS DOWN AND CRAWLING.",
        };
        public static readonly string[] TableLines =
        {
            "DIDDY SAT {0} DOWN AT {1}. {2} SECONDS TO TEAR UP THAT CONTRACT.",
            "{0} IS AT {1} WITH A PEN IN THEIR HAND. {2} SECONDS.",
        };
        public static readonly string[] FreedLines =
        {
            "{1} TORE UP {0}'S CONTRACT. {0} IS OUT OF THERE.",
            "{1} RIPPED THE DEAL IN HALF. {0} IS FREE.",
        };
    }
}
