namespace ProjectHollywood.Networking
{
    /// <summary>Human connections, including pending joins and reserved returns, take priority over lobby filler bots.</summary>
    public static class NetBotSlotRules
    {
        /// <summary>Number of filler bots to remove for one new human, or -1 if human/recovery/AI slots already fill the room.</summary>
        public static int ReplacementsForJoin(int capacity, int occupiedHumans, int bots, int reservedReturns, bool aiHunter)
        {
            if (capacity < 1 || occupiedHumans < 0 || bots < 0 || reservedReturns < 0) return -1;
            int protectedAi = aiHunter ? 1 : 0;
            if ((long)occupiedHumans + reservedReturns + protectedAi + 1 > capacity) return -1;
            long total = (long)occupiedHumans + reservedReturns + bots + (aiHunter && bots == 0 ? 1 : 0) + 1;
            int needed = total > capacity ? (int)(total - capacity) : 0;
            int replaceable = bots > protectedAi ? bots - protectedAi : 0;
            return needed <= replaceable ? needed : -1;
        }
    }
}
