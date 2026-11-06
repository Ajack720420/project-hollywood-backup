using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Owner-only: the moment you grab a receipt, a card punches in under the crosshair saying exactly what you picked up
        /// ("PHOTO TAKEN · CRATE OF BABY OIL" and where to send it), then fades. Reads the replicated carried
    /// receipt only; never writes gameplay state.
    /// </summary>
    public sealed class EvidencePickupCard : MonoBehaviour
    {
        public const float Seconds = 3f;
        private NetworkPlayerCharacter _player;
        private RectTransform _card;
        private CanvasGroup _group;
        private Text _name, _caption;
        private int _carried = -1;
        private float _age = 100f;

        public string Shown => _group != null && _group.alpha > 0f ? _name.text : null;

        public static void Attach(NetworkPlayerCharacter player)
        {
            var go = new GameObject("EvidencePickupCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<EvidencePickupCard>().Configure(player);
        }

        private void Configure(NetworkPlayerCharacter player)
        {
            _player = player;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 6;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720));
            scaler.matchWidthOrHeight = .5f;
            _card = UiFactory.CreatePanel(transform, "EvidenceCard", new Vector2(.5f, .27f), new Vector2(.5f, .27f), new Vector2(-230f, -46f), new Vector2(230f, 46f), new Color(.05f, .04f, .03f, .82f));
            _card.GetComponent<Image>().raycastTarget = false;
            _group = _card.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false; _group.alpha = 0f;
            var stripe = UiFactory.CreatePanel(_card, "GoldStripe", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 0f), new Color(1f, .78f, .3f, 1f));
            stripe.GetComponent<Image>().raycastTarget = false;
            Label("Kicker", "PHOTO TAKEN", 12, new Color(1f, .78f, .3f), new Vector2(0f, .68f), new Vector2(1f, .95f));
            _name = Label("ItemName", "", 24, Color.white, new Vector2(0f, .36f), new Vector2(1f, .74f));
            _name.fontStyle = FontStyle.Bold;
            _caption = Label("Caption", "", 13, new Color(.85f, .85f, .82f), new Vector2(0f, .06f), new Vector2(1f, .38f));
            _caption.fontStyle = FontStyle.Italic;
        }

        private Text Label(string name, string content, int size, Color color, Vector2 min, Vector2 max)
        {
            var text = UiFactory.CreateText(_card, name, content, size, TextAnchor.MiddleCenter, color, min, max, new Vector2(14f, 0f), new Vector2(-10f, 0f));
            text.raycastTarget = false;
            return text;
        }

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            int carried = _player != null && _player.IsSpawned ? _player.CarriedReceipt.Value : -1;
            UpdateCard(match, carried, Time.deltaTime);
        }

        private void UpdateCard(MatchStateNetwork match, int carried, float delta)
        {
            bool relevant = _player != null && _player.IsAlive.Value && !_player.HasEscaped.Value && !_player.IsDealt &&
                match != null && match.ReceiptMode.Value && match.Raid.Value == RaidStage.None && carried >= 0 && carried < match.Receipts.Count;
            if (!relevant)
            {
                _carried = -1; _age = Seconds; _group.alpha = 0f;
                return;
            }
            if (carried != _carried)
            {
                _name.text = ReceiptRules.ItemName(match.Receipts[carried].item);
                int photos = _player.Photos.Value;
                _caption.text = photos >= ReceiptRules.MaxPhotos ? "Phone full. Upload your photos at a STARLINK."
                    : photos > 1 ? $"{photos} photos on your phone. Nerves are slowing you down: upload them at a STARLINK."
                    : "Upload it at a STARLINK. Every photo you carry makes you more nervous.";
                _age = 0f;
                _carried = carried;
            }
            _age += delta;
            float alpha = _age < .12f ? _age / .12f : _age < Seconds - .5f ? 1f : Mathf.Clamp01((Seconds - _age) / .5f);
            _group.alpha = GameplayHudUI.IsEssentialHudVisible && !PlayerMenuUI.IsOpen ? alpha : 0f;
            float scale = CombatFeedbackRules.Punch(_age, .18f, .2f);
            _card.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
