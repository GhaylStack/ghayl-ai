using System;

namespace GhaylAI.Framework.Web.HttpResilience;

public sealed class HttpResilienceOptions
{
    public HttpResilienceOptions()
    {
        Enabled = true;

        MaxRetryAttempts = 3;
        MedianFirstRetryDelay = TimeSpan.FromSeconds(1);

        TotalTimeout = TimeSpan.FromSeconds(30);
        AttemptTimeout = TimeSpan.FromSeconds(10);

        CircuitBreakerBreakDuration = TimeSpan.FromSeconds(5);
        CircuitBreakerFailureRatio = 0.5;
        CircuitBreakerMinimumThroughput = 10;
    }

    public bool Enabled { get; set; }
    public int MaxRetryAttempts { get; set; }
    public TimeSpan MedianFirstRetryDelay { get; set; }
    public TimeSpan TotalTimeout { get; set; }
    public TimeSpan AttemptTimeout { get; set; }
    public TimeSpan CircuitBreakerBreakDuration { get; set; }
    public double CircuitBreakerFailureRatio { get; set; }
    public int CircuitBreakerMinimumThroughput { get; set; }
}
