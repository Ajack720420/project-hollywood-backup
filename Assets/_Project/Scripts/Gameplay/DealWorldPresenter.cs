using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Local rendering of the 360 Deal on every peer: the signing tables (desk, chair, the contract and a gold pen under a
    /// warm lamp, a "360" plaque) and a guest carried in Diddy's arms, snapped to him every frame before the skeletons are
    /// posed so they never trail behind. Never writes gameplay state.
    /// </summary>
    [DefaultExecutionOrder(140)]
    public sealed class DealWorldPresenter : MonoBehaviour
    {
        private const float Recline = -28f;
        private readonly List<GameObject> _tables = new List<GameObject>();
        private readonly List<Vector3> _built = new List<Vector3>();
        private readonly List<Renderer> _contracts = new List<Renderer>();
        private Material _contractLive, _contractIdle;

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool active = match != null && match.IsSpawned && match.ReceiptMode.Value && match.DealTables != null;
            SyncTables(match, active);
            foreach (var guest in NetworkPlayerCharacter.MechanicsActors)
            {
                if (guest == null || !guest.IsSpawned || !guest.IsCarried) continue;
                var carrier = guest.DealCarrier;
                if (carrier == null) continue;
                // In his arms: facing across him to his right, sitting back into the crook of his left arm.
                var t = carrier.transform;
                guest.transform.SetPositionAndRotation(t.TransformPoint(DealRules.CarryOffset),
                    Quaternion.Euler(0f, t.eulerAngles.y + 90f, 0f) * Quaternion.Euler(Recline, 0f, 0f));
            }
        }

        private void SyncTables(MatchStateNetwork match, bool active)
        {
            int count = active ? match.DealTables.Count : 0;
            bool rebuild = count != _built.Count;
            for (int i = 0; !rebuild && i < count; i++) rebuild = match.DealTables[i].position != _built[i];
            if (rebuild)
            {
                foreach (var table in _tables) if (table) Destroy(table);
                _tables.Clear(); _built.Clear(); _contracts.Clear();
                for (int i = 0; i < count; i++) { var slot = match.DealTables[i]; _tables.Add(Build(slot)); _built.Add(slot.position); }
            }
            for (int i = 0; i < _contracts.Count && i < count; i++)
            {
                bool live = match.DealTables[i].occupant != DealRules.NoOne;
                var material = live ? _contractLive : _contractIdle;
                if (_contracts[i] && _contracts[i].sharedMaterial != material) _contracts[i].sharedMaterial = material;
            }
        }

        private GameObject Build(DealTableSlot slot)
        {
            if (_contractIdle == null)
            {
                _contractIdle = Glow("DealContract", new Color(.97f, .95f, .86f), new Color(.5f, .42f, .2f));
                _contractLive = Glow("DealContractLive", new Color(1f, .78f, .3f), new Color(1.6f, .9f, .25f));
            }
            var root = new GameObject($"SigningTable_{DealRules.TableLabel(slot.label)}");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(slot.position, Quaternion.Euler(0f, slot.yaw, 0f));
            var wood = ReceiptWorldPresenter.Mat("DealWalnut", new Color(.24f, .13f, .07f));
            var gold = ReceiptWorldPresenter.Mat("DealGold", new Color(.95f, .72f, .22f));
            var leather = ReceiptWorldPresenter.Mat("DealLeather", new Color(.35f, .05f, .06f));
            var black = ReceiptWorldPresenter.Mat("PhoneBlack", new Color(.06f, .06f, .07f));
            var t = root.transform;
            // The desk: the guest sits on its near (-z) side facing +z, Diddy's side of the contract.
            ReceiptWorldPresenter.Part(t, "Desk top", PrimitiveType.Cube, new Vector3(0f, .74f, 0f), new Vector3(1.25f, .05f, .66f), wood);
            ReceiptWorldPresenter.Part(t, "Desk gold edge", PrimitiveType.Cube, new Vector3(0f, .715f, -.335f), new Vector3(1.25f, .02f, .012f), gold);
            ReceiptWorldPresenter.Part(t, "Desk front panel", PrimitiveType.Cube, new Vector3(0f, .42f, .3f), new Vector3(1.2f, .6f, .04f), wood);
            foreach (float x in new[] { -.58f, .58f })
                ReceiptWorldPresenter.Part(t, "Desk side", PrimitiveType.Cube, new Vector3(x, .37f, 0f), new Vector3(.05f, .72f, .62f), wood);
            // The contract, a gold pen and a stamp.
            var contract = ReceiptWorldPresenter.Part(t, "The 360 Deal", PrimitiveType.Cube, new Vector3(.02f, .772f, -.12f), new Vector3(.24f, .006f, .32f), _contractIdle);
            contract.transform.localRotation = Quaternion.Euler(0f, -8f, 0f);
            _contracts.Add(contract.GetComponent<Renderer>());
            var pen = ReceiptWorldPresenter.Part(t, "Gold pen", PrimitiveType.Cylinder, new Vector3(.2f, .78f, -.1f), new Vector3(.018f, .075f, .018f), gold);
            pen.transform.localRotation = Quaternion.Euler(90f, 30f, 0f);
            ReceiptWorldPresenter.Part(t, "Ink stamp", PrimitiveType.Cylinder, new Vector3(-.32f, .8f, .05f), new Vector3(.07f, .05f, .07f), black);
            // A desk lamp so the table reads in the dark.
            ReceiptWorldPresenter.Part(t, "Lamp stem", PrimitiveType.Cylinder, new Vector3(-.45f, .95f, .18f), new Vector3(.025f, .2f, .025f), gold);
            ReceiptWorldPresenter.Part(t, "Lamp shade", PrimitiveType.Cylinder, new Vector3(-.45f, 1.16f, .18f), new Vector3(.2f, .06f, .2f), leather);
            var lamp = new GameObject("Lamp light").AddComponent<Light>();
            lamp.transform.SetParent(t, false); lamp.transform.localPosition = new Vector3(-.3f, 1.25f, -.05f);
            lamp.type = LightType.Point; lamp.range = 3.4f; lamp.intensity = 1.6f; lamp.color = new Color(1f, .78f, .48f); lamp.shadows = LightShadows.None;
            // The chair (leather, gold studs) the guest is sat in.
            Vector3 chair = Quaternion.Inverse(Quaternion.Euler(0f, slot.yaw, 0f)) * (DealRules.ChairPoint(slot.position, slot.yaw) - slot.position);
            ReceiptWorldPresenter.Part(t, "Chair seat", PrimitiveType.Cube, chair + new Vector3(0f, .45f, -.04f), new Vector3(.5f, .08f, .48f), leather);
            ReceiptWorldPresenter.Part(t, "Chair back", PrimitiveType.Cube, chair + new Vector3(0f, .82f, -.28f), new Vector3(.52f, .7f, .08f), leather);
            ReceiptWorldPresenter.Part(t, "Chair back trim", PrimitiveType.Cube, chair + new Vector3(0f, 1.18f, -.28f), new Vector3(.54f, .04f, .1f), gold);
            foreach (float x in new[] { -.21f, .21f })
                foreach (float z in new[] { -.24f, .16f })
                    ReceiptWorldPresenter.Part(t, "Chair leg", PrimitiveType.Cube, chair + new Vector3(x, .2f, z), new Vector3(.04f, .41f, .04f), gold);
            // "360" in gold on the front of the desk, the side anyone coming for the guest walks up to.
            var sign = ReceiptWorldPresenter.Sign(t, "360 DEAL", new Vector3(0f, .5f, .325f), .022f, new Color(1f, .78f, .25f));
            sign.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            return root;
        }

        private static Material Glow(string name, Color albedo, Color emission)
        {
            var material = new Material(ReceiptWorldPresenter.Mat(name + "Base", albedo)) { name = name };
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            return material;
        }

        private void OnDestroy()
        {
            foreach (var table in _tables) if (table) Destroy(table);
            if (_contractIdle) Destroy(_contractIdle);
            if (_contractLive) Destroy(_contractLive);
        }
    }
}
