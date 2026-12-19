"""Static Unity asset and wiring checks. Run with python3 Tools/test_skill_vfx.py."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "Assets/Scripts"
RESOURCES = ROOT / "Assets/Resources"


def read(path):
    return path.read_text(encoding="utf-8")


class SkillVfxTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.fx = read(SCRIPTS / "UI/SkillEffectFx.cs")
        cls.ink = read(SCRIPTS / "UI/ProceduralSkillFrames.cs")
        cls.combat = read(SCRIPTS / "BattleManager.Combat.cs")
        cls.enemy = read(SCRIPTS / "BattleManager.EnemyAction.cs")
        cls.drawings = dict(re.findall(r'"(\w+)"\s*,\s*new Fx\(SkillGlyph\.(\w+)', cls.fx))

    def test_active_fellows_have_exactly_one_effect(self):
        roster = json.loads(read(RESOURCES / "Data/fellow.json"))["fellows"]
        equipped = {skill for fellow in roster for skill in fellow["skillIds"]}
        registered = re.findall(r'"(skill_\w+)"\s*,\s*new Fx\(', self.fx)
        self.assertCountEqual(equipped, registered)
        imported = re.findall(r'"skill_\w+"\s*,\s*new Fx\("(\w+)"', self.fx)
        for folder in imported:
            self.assertTrue(any((RESOURCES / "SkillFX" / folder).glob("*.png")), folder)

    def test_every_procedural_effect_has_its_own_drawing(self):
        cases = re.findall(r'case SkillGlyph\.(\w+):', self.ink)
        self.assertCountEqual(self.drawings.values(), cases)
        self.assertEqual(len(set(cases)), 12)
        self.assertEqual(len(set(re.findall(r'_ink = new Color32\(([^)]*)\)', self.ink))), 12)

    def test_ranged_effect_preserves_original_timing(self):
        self.assertIn("RangedTravelTime(skill.id, rangedDefaultTravel)", self.combat)
        self.assertIn("fx.glyph == SkillGlyph.None ? GetDuration(skillId) : fallback", self.fx)
        self.assertIn("new WaitForSeconds(travel)", self.combat)
        self.assertIn("new WaitForSeconds(meleeImpactDelay)", self.combat)
        self.assertIn("new WaitForSeconds(stationaryImpactDelay)", self.combat)

    def test_targets_share_combat_selection(self):
        self.assertIn("SelectSingleEnemy(livingEnemies, targeting)", self.combat)
        self.assertEqual(self.combat.count("SelectSingleEnemy(liveEnemies, skill.targeting)"), 3)
        self.assertIn("LowestHpAlly(livingAllies)", self.combat)
        self.assertEqual(self.combat.count("LowestHpAlly(liveAllies)"), 2)
        self.assertIn("HealTargeting(user, skill)", self.combat)
        self.assertNotIn("GetPrimaryEnemyFxPos", self.combat)

    def test_weapon_release_matches_animation_key_and_does_not_delay_damage(self):
        release = float(re.search(r'const float release = ([\d.]+)f', self.enemy)[1])
        for enemy in ("Goblin", "Raider"):
            directory = RESOURCES / "Animators/Enemies" / enemy
            clip = read(directory / "Attack2.anim").split("    attribute: m_Sprite", 1)[0]
            times = [float(s) for s in re.findall(r'^\s+- time: ([\d.]+)$', clip, re.M)]
            self.assertAlmostEqual(times[2], release, places=5)
        self.assertIn("StartCoroutine(ShowThrownWeapon(enemy, skill.id, targets, meleeImpactDelay))", self.enemy)
        self.assertNotIn("yield return StartCoroutine(ShowThrownWeapon", self.enemy)

    def test_special_attack_clips_reference_all_four_imported_frames(self):
        seen = set()
        for actor, sheet, ally in [
            ("Attacker", "Indomitable", True), ("Caster", "FireballCast", True),
            ("Goblin", "RangedAttack", False), ("Raider", "RangedAttack", False),
        ]:
            folder = RESOURCES / "RemakeV1" / ("Characters" if ally else "Enemies") / actor
            clip = read(RESOURCES / "Animators" / ("Fellows" if ally else "Enemies") / actor / "Attack2.anim")
            meta = read(folder / (sheet + ".png.meta"))
            guid = re.search(r"^guid: ([a-f0-9]{32})$", meta, re.M)[1]
            self.assertNotIn(guid, seen)
            seen.add(guid)
            ids = re.findall(r"^      internalID: (-?\d+)$", meta, re.M)
            self.assertEqual(len(set(ids)), 4)
            references = re.findall(r"fileID: (-?\d+), guid: ([a-f0-9]+), type: 3", clip)
            keys = [(file_id, guid) for file_id in ids + [ids[-1]]]
            self.assertEqual(references, keys + keys, actor)
            png = (folder / (sheet + ".png")).read_bytes()
            self.assertEqual(png[:8], b"\x89PNG\r\n\x1a\n")
            self.assertEqual(int.from_bytes(png[16:20], "big"), 2048 if actor in ("Raider", "Caster") else 1536)
            self.assertEqual(int.from_bytes(png[20:24], "big"), 512)

    def test_repeated_casts_share_only_immutable_frames(self):
        self.assertIn("_cache.TryGetValue(fx.key", self.fx)
        self.assertIn("go.AddComponent<SkillEffectPlayer>()", self.fx)
        self.assertIn("Application.quitting += ReleaseFrames", self.fx)
        self.assertIn("filterMode = FilterMode.Point", self.ink)
        self.assertIn("atlas.Apply(false, true)", self.ink)
        player = read(SCRIPTS / "UI/SkillEffectPlayer.cs")
        self.assertIn("Time.deltaTime", player)
        self.assertIn("Destroy(gameObject)", player)


if __name__ == "__main__":
    unittest.main()
