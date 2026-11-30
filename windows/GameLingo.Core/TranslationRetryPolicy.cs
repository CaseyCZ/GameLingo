namespace GameLingo.Core;

// One process-local policy for requests to the automatic Google provider.
// Isolated instances can use an injected clock for deterministic tests.
public sealed class TranslationRetryPolicy(TimeProvider? clock=null)
{
    private readonly TimeProvider time=clock??TimeProvider.System;
    private readonly object gate=new();
    private DateTimeOffset next=DateTimeOffset.MinValue;
    private int consecutiveLimits;
    private bool limited;
    public long RemainingSeconds {get{lock(gate)return (long)Math.Ceiling(Math.Max(0,(next-time.GetUtcNow()).TotalSeconds));}}
    public bool RateLimited {get{lock(gate)return limited;}}
    public bool CanRequest {get{lock(gate)return time.GetUtcNow()>=next;}}
    private void Extend(TimeSpan duration){
        var now=time.GetUtcNow();
        if(duration<TimeSpan.Zero)return;
        var until=duration>DateTimeOffset.MaxValue-now?DateTimeOffset.MaxValue:now+duration;
        if(until>next)next=until;
    }
    public bool TryBegin(){
        lock(gate){
            if(time.GetUtcNow()<next)return false;
            Extend(TimeSpan.FromSeconds(1));
            return true;
        }
    }
    public void Limited(TimeSpan? retryAfter){
        lock(gate){
            consecutiveLimits=Math.Min(5,consecutiveLimits+1);
            limited=true;
            Extend(TimeSpan.FromSeconds(Math.Min(900,60<<(consecutiveLimits-1))));
            if(retryAfter.HasValue)Extend(retryAfter.Value);
        }
    }
    public void Failed(){lock(gate)Extend(TimeSpan.FromSeconds(5));}
    public void Succeeded(){lock(gate){consecutiveLimits=0;limited=false;}}
}
