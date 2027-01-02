using UnityEngine;

namespace CoreZero
{
    public enum Mode { Sector, Endless }
    public enum Difficulty { Standard, Veteran, Corebreach }
    public enum ReactorClass { None, Vanguard, Architect, ArcTech }

    /// <summary>What the player chose before launching. The defaults are the plain game.</summary>
    public sealed class RunConfig
    {
        public Mode Mode;
        public Difficulty Difficulty;
        public ReactorClass Class;

        /// <summary>Enemy health, what enemies do to you, and what a kill is worth on the board.</summary>
        public float Toughness => Difficulty == Difficulty.Standard ? 1f : Difficulty == Difficulty.Veteran ? 1.2f : 1.45f;
        public float Harm => Difficulty == Difficulty.Standard ? 1f : Difficulty == Difficulty.Veteran ? 1.25f : 1.6f;
        public float Worth => Difficulty == Difficulty.Standard ? 1f : Difficulty == Difficulty.Veteran ? 1.5f : 2.25f;

        /// <summary>The launch screen's choices, kept between sessions.</summary>
        public static RunConfig Saved() => new RunConfig
        {
            Mode = (Mode)PlayerPrefs.GetInt("mode"), Difficulty = (Difficulty)PlayerPrefs.GetInt("difficulty"), Class = (ReactorClass)(1 + PlayerPrefs.GetInt("class")),
        };

        public static string Text(ReactorClass c) =>
            c == ReactorClass.Vanguard ? "GUNS AND BLADE +25%" : c == ReactorClass.Architect ? "+120 FLUX, WEAPONS -10%" : c == ReactorClass.ArcTech ? "COMBOS +50%" : "";

        /// <summary>Best wave and score, one pair for each mode and difficulty.</summary>
        string Key(string what) => $"{what}_{Mode}_{Difficulty}";
        public int BestWave => PlayerPrefs.GetInt(Key("topWave"));
        public int BestScore => PlayerPrefs.GetInt(Key("topScore"));

        /// <summary>True when either record fell.</summary>
        public bool Record(int wave, int score)
        {
            if (wave <= BestWave && score <= BestScore) return false;
            PlayerPrefs.SetInt(Key("topWave"), Mathf.Max(wave, BestWave));
            PlayerPrefs.SetInt(Key("topScore"), Mathf.Max(score, BestScore));
            PlayerPrefs.Save();
            return true;
        }
    }
}
