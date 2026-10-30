using System.Collections.Generic;
using ProjectHollywood.Networking;

namespace ProjectHollywood.UI
{
    // Routine updates belong in the small feed. Keep only the latest major change and warning,
    // and expire pending messages so old instructions never arrive halfway through a new objective.
    public sealed class GameplayAnnouncementQueue
    {
        public const float MaxAge = 4f;
        public readonly struct Notice
        {
            public readonly AnnouncementKind kind;
            public readonly string text;
            public readonly float at;
            public Notice(AnnouncementKind kind, string text, float at)
            { this.kind = kind; this.text = text; this.at = at; }
        }

        private readonly List<Notice> _pending = new List<Notice>(2);
        public static int Priority(AnnouncementKind kind) => kind == AnnouncementKind.Raid ? 2
            : kind == AnnouncementKind.Event || kind == AnnouncementKind.Clock ? 1 : 0;

        public void Push(AnnouncementKind kind, string text, float now)
        {
            int priority = Priority(kind);
            if (priority == 0) return;
            _pending.RemoveAll(n => now - n.at >= MaxAge || Priority(n.kind) <= priority);
            _pending.Add(new Notice(kind, text, now));
        }

        public bool TryTake(float now, out Notice notice)
        {
            _pending.RemoveAll(n => now - n.at >= MaxAge);
            int best = -1;
            for (int i = 0; i < _pending.Count; i++)
                if (best < 0 || Priority(_pending[i].kind) > Priority(_pending[best].kind)) best = i;
            if (best < 0) { notice = default; return false; }
            notice = _pending[best]; _pending.RemoveAt(best); return true;
        }

        public void Clear() => _pending.Clear();
    }
}
