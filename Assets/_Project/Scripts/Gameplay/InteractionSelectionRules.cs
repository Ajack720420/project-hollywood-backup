namespace ProjectHollywood.Gameplay
{
    public static class InteractionSelectionRules
    {
        // Available actions win over information-only objects. Within each group retain the distance/facing score.
        public static bool Prefer(bool available, float score, bool bestAvailable, float bestScore) =>
            available != bestAvailable ? available : score < bestScore;

        public static string BindPrompt(string prompt, string interact, string jump)
        {
            if (string.IsNullOrEmpty(prompt)) return string.Empty;
            // Separate brackets also let the touch HUD discover USE on a vault/window prompt.
            return prompt.Replace("[F / Space]", $"[{interact}] / [{jump}]").Replace("[F]", $"[{interact}]");
        }
    }
}
