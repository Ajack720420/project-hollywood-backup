#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest,Timeout(900000)]
        public IEnumerator DetroitDetailedFenceClearsAndRestoresAtRaidGates()
        {
            SceneManager.sceneLoaded+=PrepareSceneIdsForEditor;
            var start=SessionController.Instance.StartSoloAsync("DetroitNeighborhood",SoloRole.Survivor,SoloDifficulty.Normal,3,29107);
            yield return Until(()=>start.IsCompleted,"Solo host did not start");
            Assert.IsTrue(start.Result.success,start.Result.errorMessage);
            yield return Until(()=>MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned,"Detroit did not load",180);
            yield return Until(()=>MatchStateNetwork.Instance.Phase.Value==MatchPhase.Playing,"Offline Detroit match did not start",150);
            var presenter=Object.FindAnyObjectByType<ReceiptWorldPresenter>();Assert.IsNotNull(presenter);
            var perimeter=GameObject.Find("05 Woodland buffer and security perimeter");Assert.IsNotNull(perimeter);
            var frames=perimeter.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="ND_Service_Part").ToArray();
            Assert.AreEqual(192,frames.Length,"Every replaced pole and arm retains its original fence owner");
            var originals=frames.Select(t=>t.parent.GetComponent<MeshRenderer>()).ToArray();
            Assert.IsTrue(originals.All(r=>r && !r.enabled),"Original square fence renderers stay hidden");
            var detail=frames.SelectMany(t=>t.GetComponentsInChildren<MeshRenderer>()).ToArray();
            Assert.IsTrue(detail.All(r=>r.enabled),"Detailed fence begins visible");
            var workshop=Object.FindObjectsByType<LODGroup>().Where(g=>g.transform.Find("ND_Service_LOD")).ToArray();
            Assert.AreEqual(19,workshop.Length,"Detailed workshop props retain native LOD owners");
            foreach(var group in workshop)
            {
                var lods=group.GetLODs();Assert.AreEqual(3,lods.Length);
                Assert.IsTrue(lods[0].renderers.All(r=>r && r.transform.IsChildOf(group.transform.Find("ND_Service_LOD"))),"Detailed meshes are owned by LOD0");
                Assert.IsTrue(lods.Skip(1).All(l=>l.renderers.Length>0),"Distant imported meshes remain available");
            }
            var open=typeof(ReceiptWorldPresenter).GetMethod("OpenGate",BindingFlags.Instance|BindingFlags.NonPublic);
            var restore=typeof(ReceiptWorldPresenter).GetMethod("RestoreGate",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.IsNotNull(open);Assert.IsNotNull(restore);
            var gates=ReceiptWorldPresenter.FindGates();Assert.GreaterOrEqual(gates.Count,2);
            var log=new List<string>();int affected=0;
            try
            {
                foreach(var gate in gates)
                {
                    // Exercise the real gate presentation and collision split, then its real restoration path, in the
                    // loaded offline match. No copied version of the gate's renderer selection logic is used here.
                    var direction=gate;direction.y=0;direction.Normalize();
                    open.Invoke(presenter,new object[]{gate,gate+direction*8});
                    int hidden=detail.Count(r=>!r.enabled);affected+=hidden;
                    Assert.IsTrue(originals.All(r=>!r.enabled),"Opening a gate must not show the old square posts");
                    restore.Invoke(presenter,null);
                    Assert.IsTrue(detail.All(r=>r.enabled),"Closing/restoring the gate restores its detailed fence pieces");
                    Assert.IsTrue(originals.All(r=>!r.enabled),"Restoration must keep original placeholders disabled");
                    log.Add($"gate {gate:F2}: {hidden} detailed renderers cleared and restored");
                }
                Assert.Greater(affected,0,"The raid clears the upgraded fence, rather than leaving decorative posts across the exit");
                log.Add($"PASS {workshop.Length} workshop LOD owners, {frames.Length} fence owners, {gates.Count} raid gates");
            }
            finally
            {
                restore.Invoke(presenter,null);
                Directory.CreateDirectory("Recordings/Detroit_ServiceYards_2026-10-29");
                File.WriteAllLines("Recordings/Detroit_ServiceYards_2026-10-29/raid-gate-play.txt",log);
            }
            yield return null;
        }
    }
}
#endif
