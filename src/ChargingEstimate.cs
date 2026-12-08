namespace PeripheralBattery;

internal sealed class ChargingEstimateOptions
{
    public double MinimumObservationSeconds { get; set; }=120;
    public int MinimumIncreasePercent { get; set; }=2;
    public double RecentWindowMinutes { get; set; }=15;
    public double MaximumGapSeconds { get; set; }=120;
    public int MaximumSamples { get; set; }=120;
    internal bool Valid=>double.IsFinite(MinimumObservationSeconds) && MinimumObservationSeconds>0 &&
        MinimumIncreasePercent is >0 and <=100 && double.IsFinite(RecentWindowMinutes) &&
        RecentWindowMinutes*60>=MinimumObservationSeconds && RecentWindowMinutes<=TimeSpan.MaxValue.TotalMinutes &&
        double.IsFinite(MaximumGapSeconds) && MaximumGapSeconds>0 && MaximumSamples is >=3 and <=4096;
}
internal sealed record ChargingObservation(ushort ProductId,string Source,DateTimeOffset At,int Percent,bool Charging);
internal sealed record ChargingEstimate(bool Full,TimeSpan? Remaining,DateTimeOffset ObservedAt)
{
    public DateTimeOffset? FullAt=>Remaining is { } remaining?ObservedAt+remaining:null;
    public string CompactText
    {
        get
        {
            if(Full) return "已充满";
            if(Remaining is not { } time) return "充电·估算中";
            long minutes=(long)Math.Ceiling(time.TotalMinutes);
            return minutes<60?$"充电≈{minutes}分":minutes<600?$"充电≈{minutes/60}h{minutes%60:00}m":$"充电≈{minutes/60}h";
        }
    }
    public string Description=>Full?"电量已达 100%":Remaining is { } time?
        $"预计还需约 {(time.TotalMinutes<60?$"{Math.Ceiling(time.TotalMinutes):0} 分钟":$"{(int)time.TotalHours} 小时 {time.Minutes} 分钟")}，约 {FullAt:HH:mm} 充满\n依据本次最近的充电进度估算，接近满电时可能变慢":
        "正在采集充电进度，电量有足够增长后显示预计充满时间";
}

// Uses this charging session's measured progress, never a model-specific fixed rate.
internal sealed class ChargingEstimator
{
    readonly ChargingEstimateOptions options;
    readonly List<ChargingObservation> samples=new();
    internal IReadOnlyList<ChargingObservation> History=>samples.ToArray();
    internal ChargingEstimator(ChargingEstimateOptions? options=null)
        =>this.options=options is { Valid:true }?options:new();
    internal void Restore(IEnumerable<ChargingObservation> history,DateTimeOffset now)
    {
        Reset();
        foreach(var sample in history.TakeLast(options.MaximumSamples))
            if(sample.At<=now) Observe(sample);
        if(samples.Count>0 && (now-samples[^1].At).TotalSeconds>options.MaximumGapSeconds) Reset();
    }
    internal void Reset()=>samples.Clear();
    internal ChargingEstimate? Observe(ChargingObservation reading)
    {
        if(reading.Percent is <0 or >100 || !reading.Charging) { Reset(); return null; }
        if(samples.Count>0)
        {
            var last=samples[^1];
            if(reading.ProductId!=last.ProductId || reading.Source!=last.Source || reading.At<last.At ||
                (reading.At-last.At).TotalSeconds>options.MaximumGapSeconds || reading.Percent<last.Percent) Reset();
            else if(reading.At==last.At) return Calculate();
        }
        samples.Add(reading);
        samples.RemoveAll(s=>(reading.At-s.At).TotalMinutes>options.RecentWindowMinutes);
        if(samples.Count>options.MaximumSamples) samples.RemoveRange(0,samples.Count-options.MaximumSamples);
        return Calculate();
    }
    ChargingEstimate Calculate()
    {
        var last=samples[^1];
        if(last.Percent==100) return new(true,TimeSpan.Zero,last.At);
        var first=samples[0];
        double elapsed=(last.At-first.At).TotalSeconds;
        int rise=last.Percent-first.Percent;
        if(samples.Count<3 || elapsed<options.MinimumObservationSeconds || rise<options.MinimumIncreasePercent)
            return new(false,null,last.At);
        double meanX=samples.Average(s=>(s.At-first.At).TotalSeconds),meanY=samples.Average(s=>(double)s.Percent);
        double covariance=0,variance=0;
        foreach(var s in samples)
        {
            double x=(s.At-first.At).TotalSeconds-meanX;
            covariance+=x*(s.Percent-meanY); variance+=x*x;
        }
        double rate=Math.Min(covariance/variance,rise/elapsed);
        double seconds=(100-last.Percent)/rate;
        // A stalled reading or an unrepresentable forecast cannot be an ETA.
        double availableSeconds=(DateTimeOffset.MaxValue-last.At).TotalSeconds;
        if(!double.IsFinite(seconds) || rate<=0 || seconds<=0 || seconds>availableSeconds-60)
            return new(false,null,last.At);
        return new(false,TimeSpan.FromMinutes(Math.Ceiling(seconds/60)),last.At);
    }
}
