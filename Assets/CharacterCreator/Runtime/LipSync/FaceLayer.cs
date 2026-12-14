using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// Something that adds to a talking face every frame: idle life, looking at someone, a listener's mood (<see cref="FaceLife"/>).
    /// The <see cref="LipSyncPlayer"/> is the only thing that writes the face: it asks its layers once per frame, merges what they
    /// add with the line it shows and writes the result (a second writer would fight it and flicker).
    /// Register with <see cref="LipSyncPlayer.AddLayer"/>.
    /// </summary>
    public interface IFaceLayer
    {
        /// <summary>Add this frame's values to <paramref name="frame"/>. Called once per frame (or per offline render step).
        /// Work from <see cref="FaceFrame.time"/>, never from Time.deltaTime: the same time must give the same face.</summary>
        void Evaluate(FaceFrame frame);
    }

    /// <summary>
    /// One frame of a face as its layers see it (inputs, set by the player) and add to (outputs).
    /// How the player merges the outputs with the line:
    /// <list type="bullet">
    /// <item>mouth (jaw*, mouth*, tongueOut, cheekPuff): the line's own; layer values only while silent (x (1 - lineWeight));</item>
    /// <item>blinks: the line's when it has blinks of its own, else the layers' pulses (the larger of the two);</item>
    /// <item>gaze: the line's eyeLook values and the layers' as signed directions, added and clamped;</item>
    /// <item>brows, cheeks, nose, squints: added, clamped to 0..1;</item>
    /// <item>head: degrees added to the line's.</item>
    /// </list>
    /// </summary>
    public sealed class FaceFrame
    {
        // ------------------------------------------------------------------ inputs
        /// <summary>Layer clock in seconds: game time, or the time an offline render pins (<see cref="LipSyncPlayer.LayerTimeOverride"/>).</summary>
        public double time;
        /// <summary>How much of a spoken line is shown this frame (0 = silent, 1 = talking).</summary>
        public float lineWeight;
        /// <summary>The line shown has blinks of its own (the layers' blinks are then left out while it plays).</summary>
        public bool lineHasBlinks;
        /// <summary>The character's root: head angles and gaze are in its frame (+x right, +y up, +z forward).</summary>
        public Transform root;
        /// <summary>The character's head bone (may be null).</summary>
        public Transform head;
        /// <summary>Head angles the line adds this frame, degrees (x pitch + = nod down, y yaw + = turn right, z roll + = tilt left).</summary>
        public Vector3 lineHead;

        // ------------------------------------------------------------------ outputs
        /// <summary>Blink pulses 0..1 (the player keeps the larger of the line's lids and these).</summary>
        public float blinkLeft, blinkRight;
        /// <summary>Eye directions as signed eyeLook amounts per eye: x + = toward the character's right, y + = up
        /// (1 = the full eyeLookIn/Out/Up/Down shape).</summary>
        public Vector2 gazeLeft, gazeRight;
        /// <summary>Degrees added to the head (same axes as <see cref="lineHead"/>).</summary>
        public Vector3 headDegrees;

        readonly Dictionary<string, float> _shapes = new Dictionary<string, float>();

        /// <summary>Add to a face channel (ARKit name, 0..1 delta from the resting face).</summary>
        public void Add(string channel, float value)
        {
            if (string.IsNullOrEmpty(channel) || value == 0f) return;
            _shapes[channel] = _shapes.TryGetValue(channel, out var v) ? v + value : value;
        }

        /// <summary>What the layers added so far, per channel.</summary>
        public IReadOnlyDictionary<string, float> Shapes => _shapes;

        public float Added(string channel) => _shapes.TryGetValue(channel, out var v) ? v : 0f;

        internal Dictionary<string, float> Table => _shapes;   // allocation-free enumeration for the player

        internal void Begin(double layerTime, float weight, bool hasBlinks, Transform characterRoot, Transform headBone, Vector3 head)
        {
            time = layerTime;
            lineWeight = weight;
            lineHasBlinks = hasBlinks;
            root = characterRoot;
            this.head = headBone;
            lineHead = head;
            blinkLeft = blinkRight = 0f;
            gazeLeft = gazeRight = Vector2.zero;
            headDegrees = Vector3.zero;
            _shapes.Clear();
        }
    }
}
