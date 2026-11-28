using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8012.Configuration;
using TradingSystem.Signals.Abstractions;
using TradingSystem.Signals.Constants;
using TradingSystem.Signals.Models;

namespace StrategyService.Bots.Bot8012.Grid;

public sealed class Bot8012SignalGenerator(
    IOptions<Bot8012Options> options)
    :ITradingSignalGenerator
{
    private readonly Bot8012Options _options = options.Value;
    
    public string BotName => _options.BotName;
    
    public string StrategyVersion => _options.StrategyVersion;
   
    public IReadOnlyCollection<string> SupportedSymbols => [_options.Symbol];
 
    public ValueTask<GeneratedTradingSignal?> GenerateAsync(MarketIndicatorSnapshot x, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        
        if(!_options.SignalRules.Enabled)
            return ValueTask.FromResult<GeneratedTradingSignal?>(null);
        
        var side = Match(x, true) 
            ? "LONG" : Match(x, false)
            ? "SHORT" : null;
        
        if(side is null 
            || (side=="LONG" && !_options.EnableLong) 
            || (side=="SHORT" && !_options.EnableShort))
            return ValueTask.FromResult<GeneratedTradingSignal?>(null);
        
        return ValueTask.FromResult<GeneratedTradingSignal?>(new(
            Guid.NewGuid().ToString("N"), 
            BotName, 
            StrategyVersion, 
            x.Symbol, 
            side, 
            "internal-indicators", 
            x.CandleCloseTimeUtc, 
            x.CandleOpenTimeUtc, 
            x.Interval, 
            x.Close, 
            "Configured indicators aligned.", 
            new Dictionary<string, object?>{{"indicators", x.Indicators}}));   
    }
    
    private bool Match(MarketIndicatorSnapshot x, bool longSide)
    {
        var rules = _options.SignalRules;
        
        if(rules.RequireBollingerBreakout 
            && (!x.TryGet(longSide ? IndicatorKeys.BollingerUpper : IndicatorKeys.BollingerLower, out var b) 
            || (longSide ? x.Close <= b : x.Close >= b)))
            return false;
        
        if(rules.RequireSmmaAlignment 
            && (!x.TryGet(IndicatorKeys.SmmaFast, out var f) 
            || !x.TryGet(IndicatorKeys.SmmaSlow, out var s) 
            || (longSide ? f <= s : f >= s)))
            return false;
        
        if(rules.RequireAlligatorAlignment 
            && (!x.TryGet(IndicatorKeys.AlligatorLips, out var l) 
            || !x.TryGet(IndicatorKeys.AlligatorTeeth, out var t) 
            || !x.TryGet(IndicatorKeys.AlligatorJaw, out var j) 
            || (longSide ? !(l > t && t > j) : !(l < t && t < j))))
            return false;
        
        return true;
    }
}
