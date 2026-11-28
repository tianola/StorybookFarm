#nullable enable
using System.Collections.Concurrent;

namespace StorybookFarm.Server;

public sealed class CrimeService
{
    private readonly ConcurrentDictionary<string, WantedLevel> wanted = new();
    
    public void CommitCrime(string playerId, CrimeType crime)
    {
        var level = wanted.GetOrAdd(playerId, new WantedLevel());
        level.Stars = Math.Min(5, level.Stars + GetStarsForCrime(crime));
        level.LastCrime = DateTime.UtcNow;
        level.ActiveCrimes.Add(crime);
    }
    
    public int GetWantedStars(string playerId)
    {
        if (wanted.TryGetValue(playerId, out var level))
        {
            // Decay over time
            if ((DateTime.UtcNow - level.LastCrime).TotalMinutes > 10)
            {
                level.Stars = Math.Max(0, level.Stars - 1);
                level.LastCrime = DateTime.UtcNow;
            }
            return level.Stars;
        }
        return 0;
    }
    
    private int GetStarsForCrime(CrimeType crime) => crime switch
    {
        CrimeType.Theft => 1,
        CrimeType.Assault => 2,
        CrimeType.RecklessDriving => 1,
        CrimeType.Murder => 5,
        _ => 1
    };
}

public enum CrimeType
{
    Theft,
    Assault,
    RecklessDriving,
    Murder,
    Vandalism
}

public sealed class WantedLevel
{
    public int Stars { get; set; }
    public DateTime LastCrime { get; set; } = DateTime.UtcNow;
    public List<CrimeType> ActiveCrimes { get; set; } = new();
}
