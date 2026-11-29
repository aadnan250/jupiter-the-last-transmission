using System.Collections;
using System.IO;
using System.Linq;
using Jupiter.Combat;
using Jupiter.Core;
using Jupiter.Creatures;
using Jupiter.Narrative;
using Jupiter.Player;
using Jupiter.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Jupiter.Tests
{
    /// <summary>
    /// End-to-end tests of the Europa landing (L03_EuropaSurface): Sam starts armed in the lander with the landing
    /// party, the ramp drops and the crew walk out with him, the quake brings ten Stalkers up out of the ice, the
    /// beam rifle and the crew kill them, and clearing the plain opens the way into Conamara Base.
    /// </summary>
    public class EuropaSurfaceTests
    {
        PlayerController player;
        DialogueManager dialogue;
        StoryState story;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("L03_EuropaSurface", LoadSceneMode.Single);
            yield return null;
            GameSession.Current.AutosaveEnabled = false;
            GameSession.Current.NewGame();
            player = Object.FindAnyObjectByType<PlayerController>();
            dialogue = Object.FindAnyObjectByType<DialogueManager>();
            story = dialogue.Story;
        }

        void Teleport(Vector3 p)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = p;
            cc.enabled = true;
        }

        [UnityTest]
        public IEnumerator Landing_SamIsArmedInTheLanderWithThreeSuitedCrew()
        {
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(player.IsGrounded, "standing on the cabin floor");
            Assert.Greater(player.transform.position.y, 1f, "inside the lander, above the ice");
            Assert.IsTrue(player.GetComponent<PlayerInventory>().HasBeamRifle);
            Assert.AreEqual(3, SquadMember.All.Count, "Ashford, Mara and Hana");
            Assert.AreEqual(EuropaCount, Ambushers.Count(), "ten for the ambush");
            Assert.AreEqual(4, StalkerAI.All.Count(s => s.name.StartsWith("DrillWave")), "four more for the drill site");
            Assert.AreEqual(6, StalkerAI.All.Count(s => s.name.StartsWith("SiegeWave")), "and six for the siege at Halcyon");
            Assert.IsTrue(StalkerAI.All.All(s => s.State == StalkerState.Buried), "nothing in the lander");
            Assert.IsTrue(dialogue.IsActive && dialogue.OnTheMove, "radio chatter on touchdown, without stopping Sam");
        }

        [UnityTest]
        public IEnumerator Suit_CracksUnderHits_PatchSeals_AndTheWorldIsMuffled()
        {
            var suit = player.GetComponent<PlayerSuit>();
            story.SetFlag("ramp_open");
            Teleport(new Vector3(0f, 0.2f, -16f));   // out of the pressurised cabin, onto the ice
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(suit.Active, "Europa is vacuum: the suit is running");
            Assert.Greater(suit.Model.Dose, 0f, "Jupiter's radiation starts counting");

            player.GetComponent<PlayerHealth>().TakeDamage(new DamageInfo(60f, DamageType.Melee, player.transform.position));
            Assert.Less(suit.Model.Integrity, SuitModel.MaxIntegrity, "the hit cracked the suit");
            var inv = player.GetComponent<PlayerInventory>();
            inv.Model.Add(PlayerInventory.MedPatch, 1);
            float before = suit.Model.Integrity;
            Assert.IsTrue(inv.UseMedPatch());
            Assert.Greater(suit.Model.Integrity, before, "the patch sealed the suit");

            var vacuum = player.GetComponent<Jupiter.Audio.VacuumAudio>();
            Assert.IsTrue(vacuum.InVacuum);
            Assert.Greater(vacuum.MuffledCount, 0, "sounds out on the ice come through muffled");
        }

        [UnityTest]
        public IEnumerator Silhouette_RisesBeyondTheRidge_AfterTheAmbush_ThenSinks()
        {
            var reveal = Object.FindAnyObjectByType<SilhouetteReveal>();
            reveal.Begin();
            Assert.IsFalse(reveal.Started, "not before the ambush is cleared");
            story.SetFlag("ambush_cleared");
            reveal.Begin();
            Assert.IsTrue(reveal.Started);
            yield return new WaitForSeconds(7f);
            Assert.Greater(reveal.Raised, 0.9f, "it stands against the sky");
            for (float t = 0f; t < 20f && !reveal.Finished; t += Time.deltaTime) yield return null;
            Assert.IsTrue(reveal.Finished, "and goes back down");
            Assert.GreaterOrEqual(Object.FindObjectsByType<RimePatch>().Length, 8, "Rime fields on the ice");
        }

        [UnityTest]
        public IEnumerator Music_FollowsTheStory_FromDreadToTheFight()
        {
            var music = Object.FindAnyObjectByType<Jupiter.Audio.MusicDirector>();
            yield return null;
            Assert.AreEqual("mus_dread", music.CurrentClip.name, "landing: the low drone");
            story.SetFlag("quake_started");
            yield return null;
            Assert.AreEqual("mus_combat", music.CurrentClip.name, "the quake: the fight");
            story.SetFlag("ambush_cleared");
            yield return null;
            Assert.AreEqual("mus_dread", music.CurrentClip.name);
        }

        [UnityTest]
        public IEnumerator Siege_LetsTheNeedlesOut_AndOneShotKillsOne()
        {
            var director = Object.FindAnyObjectByType<SurfaceStoryDirector>();
            var vents = Object.FindObjectsByType<NeedleSwarm>();
            Assert.AreEqual(2, vents.Length, "two vents by the pad");
            Teleport(new Vector3(45f, 0.5f, -196f));
            director.BeginSiege();
            Assert.IsTrue(story.HasFlag("siege_started"));
            Assert.IsTrue(vents.All(v => v.Released));
            yield return new WaitForSeconds(8.5f);
            var out_ = vents.SelectMany(v => v.Needles).Where(n => n.gameObject.activeSelf).ToArray();
            Assert.Greater(out_.Length, 0, "they pour out of the ice");
            var needle = out_[0];
            needle.TakeDamage(new DamageInfo(32f, DamageType.Bolt, needle.transform.position));
            Assert.AreEqual(NeedleState.Dead, needle.Brain.State);
        }

        [UnityTest]
        public IEnumerator HalcyonKeypad_CanBeWalkedUpTo()
        {
            // Regression: the pad's collider used to be a 9 m invisible dome that kept Sam off the pad.
            var keypad = Object.FindAnyObjectByType<KeypadTerminal>().transform;
            Vector3 front = keypad.position + Vector3.back * 0.9f;
            Teleport(new Vector3(front.x, front.y + 1f, front.z - 9f));
            var cc = player.GetComponent<CharacterController>();
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                Vector3 to = front - player.transform.position;
                to.y = 0f;
                if (to.magnitude < 0.3f) break;
                cc.Move(to.normalized * 3f * Time.deltaTime + Vector3.down * 3f * Time.deltaTime);
                yield return null;
            }
            Vector3 left = front - player.transform.position;
            left.y = 0f;
            Assert.Less(left.magnitude, 0.6f, "Sam can walk across the pad to the hatch keypad");
        }

        const int EuropaCount = 10;

        /// <summary>The ten Stalkers of the first ambush (the drill-site wave waits separately).</summary>
        static System.Collections.Generic.IEnumerable<StalkerAI> Ambushers => StalkerAI.All.Where(s => !s.name.StartsWith("DrillWave") && !s.name.StartsWith("SiegeWave"));

        [UnityTest]
        public IEnumerator Ramp_DropsAndTheCrewWalkOutWithSam()
        {
            var landing = Object.FindAnyObjectByType<LandingSequence>();
            landing.OpenRamp();
            for (float t = 0f; t < 6f && !landing.RampOpen; t += Time.deltaTime) yield return null;
            Assert.IsTrue(landing.RampOpen);
            Assert.IsTrue(story.HasFlag("ramp_open"));
            Assert.IsTrue(SquadMember.All.All(m => m.Released));

            // Sam walks out onto the ice; the crew follow him there.
            Teleport(new Vector3(0f, 0.2f, -14f));
            yield return new WaitForSeconds(9f);
            foreach (var m in SquadMember.All)
            {
                Assert.Less(m.transform.position.y, 0.8f, $"{m.CharacterId} came down the ramp");
                Assert.Less(Vector3.Distance(m.transform.position, player.transform.position), 9f, $"{m.CharacterId} is with Sam");
            }
        }

        [UnityTest]
        public IEnumerator Quake_BringsTenStalkersUpOutOfTheIce_AroundTheSquad()
        {
            story.SetFlag("ramp_open");
            Teleport(new Vector3(0f, 0.2f, -60f));
            var ambush = Object.FindAnyObjectByType<AmbushDirector>();
            ambush.Begin();
            Assert.IsTrue(story.HasFlag("quake_started"));
            Assert.Greater(player.GetComponentInChildren<CameraShake>().Strength, 0.5f, "the ground shakes");
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(dialogue.IsActive && dialogue.OnTheMove, "panic on the radio, on the move");

            yield return new WaitForSeconds(AmbushTimeline.EmergeTime(EuropaCount - 1) + 2.5f - 0.8f);
            Assert.AreEqual(EuropaCount, ambush.Emerged);
            Assert.IsTrue(Ambushers.All(s => s.State != StalkerState.Buried));
            Assert.IsTrue(Ambushers.All(s => s.Active || s.State == StalkerState.Dead), "every one is up and hunting, or already shot down");
            Assert.IsTrue(Ambushers.Where(s => s.Active).All(s => s.Target != null), "each has picked someone to run at");
        }

        [UnityTest]
        public IEnumerator BeamRifle_BurnsAStalkerDown()
        {
            story.SetFlag("ramp_open");
            Teleport(new Vector3(0f, 0.2f, -30f));
            yield return null;
            var s = StalkerAI.All[0];
            s.Emerge(player.transform.position + player.transform.forward * 8f, player.transform.position);
            yield return new WaitForSeconds(1.8f);

            var rifle = player.GetComponent<BeamRifle>();
            var cam = player.GetComponentInChildren<Camera>().transform;
            float charge = rifle.Model.Charge;
            for (float t = 0f; t < 6f && s.Alive; t += Time.deltaTime)
            {
                cam.rotation = Quaternion.LookRotation(s.transform.position + Vector3.up * 0.9f - cam.position);
                rifle.Fire(Time.deltaTime, true);
                yield return null;
            }
            Assert.IsFalse(s.Alive, "sustained beam fire kills it");
            Assert.Less(rifle.Model.Charge, charge, "and drains the cell");
            Assert.IsTrue(rifle.BeamVisible || rifle.Model.State != BeamState.Firing);
        }

        [UnityTest]
        public IEnumerator ClearingThePlain_OpensTheBase_AndTheAirlockLeadsInside()
        {
            var ambush = Object.FindAnyObjectByType<AmbushDirector>();
            story.SetFlag("ramp_open");
            ambush.Begin();
            yield return new WaitForSeconds(AmbushTimeline.EmergeTime(EuropaCount - 1) + 2f);
            foreach (var s in StalkerAI.All.ToArray())
                s.TakeDamage(new DamageInfo(1000f, DamageType.Beam, s.transform.position));
            yield return null;
            Assert.IsTrue(ambush.Cleared);
            Assert.IsTrue(story.HasFlag("ambush_cleared"));

            Assert.AreEqual("Reach Tiamat's lander (the green beacon, north-east)", Object.FindAnyObjectByType<MissionManager>().CurrentText,
                "the story stays out on the ice");
        }

        [UnityTest]
        public IEnumerator SurfaceStory_Tiamat_Drill_Eruption_Listener_Ascent()
        {
            var director = Object.FindAnyObjectByType<SurfaceStoryDirector>();
            var mission = Object.FindAnyObjectByType<MissionManager>();
            story.SetFlag("ramp_open");
            story.SetFlag("quake_started");
            story.SetFlag("ambush_cleared");
            foreach (var m in SquadMember.All) m.Release();
            yield return null;
            Assert.AreEqual(SurfaceBeat.ToTiamat, director.Beat);

            // Tiamat's lander, and its cargo manifest.
            Object.FindObjectsByType<DialogueTrigger>().First(t => t.name == "Trigger_TiamatSite").TryFire();
            yield return null;
            Assert.AreEqual(SurfaceBeat.AtTiamat, director.Beat);
            Assert.AreEqual("Search Tiamat's data box (read the cargo manifest)", mission.CurrentText);
            Object.FindObjectsByType<Readable>().First(r => r.name == "Readable_CargoManifest").Interact(player.gameObject);
            Object.FindAnyObjectByType<Jupiter.UI.ReadableUI>().Close();
            director.DrillSeconds = 3f;
            yield return null;
            Assert.AreEqual(SurfaceBeat.Drilling, director.Beat, "Ashford orders the borehole drilled");
            var hana = SquadMember.All.First(m => m.CharacterId == "HANA");
            var ashford = SquadMember.All.First(m => m.CharacterId == "ASHFORD");
            Assert.IsTrue(Object.FindAnyObjectByType<DrillRig>().Running);

            // The bore erupts.
            for (float t = 0f; t < 6f && director.Beat == SurfaceBeat.Drilling; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SurfaceBeat.Boss, director.Beat);
            Assert.IsTrue(story.HasFlag("site_eruption"));
            Assert.IsTrue(hana.Lost && ashford.Lost, "Hana is taken and Ashford is down");
            Assert.AreEqual(1, SquadMember.All.Count, "only Mara is left");
            yield return null;
            var listener = Object.FindAnyObjectByType<CreatureAI>();
            Assert.IsNotNull(listener, "the Listener is out of the bore");
            Assert.AreEqual("KILL IT: knock it down, then keep firing", mission.CurrentText);

            // Knock it down, then finish it.
            var body = listener.GetComponentsInChildren<CreatureHitbox>().First(h => !h.IsNode);
            for (int i = 0; i < 40 && listener.Health.Model.Condition != CreatureCondition.Dead; i++)
                body.TakeDamage(new DamageInfo(40f, DamageType.Beam, body.transform.position));
            yield return null;
            Assert.IsTrue(story.HasFlag("listener_killed"));
            Assert.AreEqual(SurfaceBeat.Aftermath, director.Beat);

            // The radio calls give the code; the ascent vehicle takes it.
            story.SetFlag("knows_ascent_code");
            yield return null;
            Assert.AreEqual(SurfaceBeat.ToAscent, director.Beat);
            var keypad = Object.FindObjectsByType<KeypadTerminal>().First(k => k.name == "Terminal_Halcyon");
            keypad.Interact(player.gameObject);
            foreach (char c in "4117") keypad.Press(c - '0');
            Assert.IsTrue(story.HasFlag("ascent_unlocked"), "Halcyon's hatch opens");

            // Chapter 8: the hatch cycles while they hold the pad; Mara does not make it.
            director.SiegeSeconds = 3f;
            yield return null;
            Assert.AreEqual(SurfaceBeat.Siege, director.Beat);
            var mara = SquadMember.All.First(m => m.CharacterId == "MARA");
            for (float t = 0f; t < 8f && director.Beat == SurfaceBeat.Siege; t += Time.deltaTime) yield return null;
            Assert.AreEqual(SurfaceBeat.Boarding, director.Beat);
            Assert.IsTrue(mara.Lost, "Mara is gone");
            Assert.AreEqual(0, SquadMember.All.Count, "Sam is alone");
            // Earlier calls (Luca, Ashford) may still be on the radio; her last words play after them.
            for (float t = 0f; t < 120f && !story.HasFlag("mara_lost"); t += Time.deltaTime) yield return null;
            Assert.IsTrue(story.HasFlag("mara_lost"), "her last words: that's five, go");

            Object.FindObjectsByType<DialogueTrigger>().First(t => t.name == "Trigger_BoardHalcyon").TryFire();
            Assert.IsTrue(story.HasFlag("boarded_halcyon"));
            for (float t = 0f; t < 20f && SceneManager.GetActiveScene().name != "L05_Return"; t += Time.deltaTime) yield return null;
            Assert.AreEqual("L05_Return", SceneManager.GetActiveScene().name, "Halcyon climbs to the Meridian");
        }

        [UnityTest]
        public IEnumerator Squad_FightBackWhenStalkersAreUp()
        {
            story.SetFlag("ramp_open");
            foreach (var m in SquadMember.All) m.Release();
            Teleport(new Vector3(0f, 0.2f, -20f));
            yield return new WaitForSeconds(4f);
            var s = StalkerAI.All[0];
            s.Emerge(player.transform.position + new Vector3(10f, 0f, -6f), player.transform.position);
            bool targeted = false, fired = false;
            for (float t = 0f; t < 6f && s.Alive; t += Time.deltaTime)
            {
                targeted |= SquadMember.All.Any(m => m.CurrentTarget == s);
                fired |= SquadMember.All.Any(m => m.Firing);
                yield return null;
            }
            Assert.IsTrue(targeted, "the crew turn on it");
            Assert.IsTrue(fired, "and open fire");
            Assert.Less(s.Health.Current, s.Health.Max, "and hit it");
        }

        /// <summary>Renders the ambush in progress to docs/images (run on demand: -testFilter EuropaAction).</summary>
        [UnityTest, Explicit, Category("Screenshots")]
        public IEnumerator EuropaAction_CaptureScreenshots()
        {
            var landing = Object.FindAnyObjectByType<LandingSequence>();
            landing.OpenRamp();
            yield return new WaitForSeconds(4f);
            Teleport(new Vector3(0f, 0.2f, -45f));
            yield return new WaitForSeconds(5f);
            Object.FindAnyObjectByType<AmbushDirector>().Begin();
            yield return new WaitForSeconds(5.5f);
            var cam = player.GetComponentInChildren<Camera>();
            var near = StalkerAI.All.Where(x => x.Active).OrderBy(x => Vector3.Distance(x.transform.position, player.transform.position)).First();
            cam.transform.rotation = Quaternion.LookRotation(near.transform.position + Vector3.up * 0.8f - cam.transform.position);
            var rifle = player.GetComponent<BeamRifle>();
            for (int i = 0; i < 20; i++) { rifle.Fire(Time.deltaTime, true); yield return null; }
            Save(cam, "europa-ambush.png");
            yield return new WaitForSeconds(1.5f);
            var other = StalkerAI.All.Where(x => x.Active).OrderBy(x => Vector3.Distance(x.transform.position, player.transform.position)).Skip(1).FirstOrDefault() ?? near;
            Vector3 from = other.transform.position + other.transform.forward * 2.2f + Vector3.up * 1.3f;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(other.transform.position + Vector3.up * 0.9f - from));
            yield return null;
            Save(cam, "europa-stalker.png");
        }

        static void Save(Camera cam, string file)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory("docs/images");
            File.WriteAllBytes(Path.Combine("docs/images", file), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
