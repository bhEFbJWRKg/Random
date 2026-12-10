using UnityEngine;

// Put this on the Player to see and edit every skill while playing.
// Each row shows the level, the experience (practice), how much the next level needs, and what the skill does right now.
// Change a Level or an Experience value and it's applied straight away.
// (If the Skills component is in Debug Mode, changing a Level changes its Debug Level instead.)
[DefaultExecutionOrder(500)]
public class SkillStats : MonoBehaviour
{
    [System.Serializable]
    public class Row
    {
        public string name;                            // shows as the row's title
        [Range(0, 10)] public int level;
        [Tooltip("Experience so far. Edit it to jump ahead")]
        public float experience;
        [Tooltip("Experience needed for the next level")]
        public string nextLevelAt;
        [Tooltip("What this skill does for him right now")]
        public string effect;
        [Tooltip("How to train it")]
        public string train;

        [System.NonSerialized] public Skills.Id id;
        [System.NonSerialized] public int lastLevel = -1;
        [System.NonSerialized] public float lastExperience = -1f;
    }

    [System.Serializable]
    public class Body
    {
        [Tooltip("Edit to set his health")]
        public float health;
        [Tooltip("Edit to set his breath")]
        public float breath;
        [Tooltip("Fatigue %: how much of his max breath is worn down. Edit to set it")]
        public float fatigue;
        public string maxBreath;
        public string outOfBreath;
        public string jumpHeightNow;
        public string sprintSpeedNow;
        public string brokenBones;
        public string blood;
        public string heartRate;
        public string bleeding;

        [System.NonSerialized] public float lastHealth = -1f, lastBreath = -1f, lastFatigue = -1f;
    }

    [Tooltip("Only works while playing")]
    public Body body = new Body();
    public Row[] skills = new Row[0];

    private StickmanController controller;
    private Skills set;
    private bool built;

    private void Start()
    {
        controller = GetComponent<StickmanController>();
    }

    private void Update()
    {
        if (controller == null) controller = GetComponent<StickmanController>();
        if (controller == null) return;
        if (set == null) set = controller.SkillSet;
        if (set == null) return;
        if (!built) { Build(); built = true; }

        foreach (Row r in skills)
        {
            // You changed it in the Inspector: apply it
            if (r.lastLevel >= 0 && r.level != r.lastLevel) set.SetLevel(r.id, r.level);
            else if (r.lastExperience >= 0f && !Mathf.Approximately(r.experience, r.lastExperience)) set.SetPractice(r.id, r.experience);

            Skills.Skill s = set.Get(r.id);
            r.level = set.Level(r.id);
            r.experience = Mathf.Round(s.practice * 10f) / 10f;
            r.nextLevelAt = s.level >= 10 ? "maxed out" : $"{set.PracticeFor(s, s.level + 1):0}  ({set.PracticeFor(s, s.level + 1) - s.practice:0} to go)";
            r.effect = controller.SkillEffect(r.id);
            r.lastLevel = r.level;
            r.lastExperience = r.experience;
        }

        Body b = body;
        if (b.lastHealth >= 0f && !Mathf.Approximately(b.health, b.lastHealth)) controller.SetHealth(b.health);
        if (b.lastBreath >= 0f && !Mathf.Approximately(b.breath, b.lastBreath)) controller.SetBreath(b.breath);
        if (b.lastFatigue >= 0f && !Mathf.Approximately(b.fatigue, b.lastFatigue)) controller.SetFatigue(b.fatigue);
        b.health = Mathf.Round(controller.Health * 10f) / 10f;
        b.breath = Mathf.Round(Mathf.Max(0f, controller.Stamina) * 10f) / 10f;
        b.fatigue = Mathf.Round(controller.Fatigue * 10f) / 10f;
        b.maxBreath = $"{controller.StaminaCap:0} of {controller.MaxStamina:0}";
        b.outOfBreath = controller.Winded ? "YES" : "no";
        b.jumpHeightNow = $"{controller.JumpHeightNowM * 100f:0} cm";
        b.sprintSpeedNow = $"{controller.SprintSpeedNowMs:0.0} m/s";
        b.brokenBones = controller.BrokenList;
        b.blood = $"{controller.BloodLeft:0.00} L ({(1f - controller.BloodLossShare) * 100f:0}%)";
        b.heartRate = $"{controller.HeartRate:0} bpm";
        b.bleeding = controller.BleedingPerMinute > 0.005f ? $"{controller.BleedingPerMinute:0.00} L/min" : "not bleeding";
        b.lastHealth = b.health; b.lastBreath = b.breath; b.lastFatigue = b.fatigue;
    }

    private void Build()
    {
        var list = new System.Collections.Generic.List<Row>();
        foreach (Skills.Id id in set.AllIds)
        {
            Skills.Skill s = set.Get(id);
            list.Add(new Row { id = id, name = $"{s.branch}: {s.name}", train = s.howToTrain });
        }
        skills = list.ToArray();
    }
}
