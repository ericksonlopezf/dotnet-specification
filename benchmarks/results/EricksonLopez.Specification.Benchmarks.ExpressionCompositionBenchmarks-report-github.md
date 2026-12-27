```

BenchmarkDotNet v0.16.0-preview.1, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.26GHz, 1 CPU, 4 logical and 2 physical cores
Memory: 15.33 GB Total, 8.58 GB Available
.NET SDK 10.0.405
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method                                  | Mean     | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|---------------------------------------- |---------:|------:|--------:|-------:|----------:|------------:|
| &#39;Manual: x =&gt; left &amp;&amp; right&#39;            | 341.8 ns |  1.00 |    0.00 | 0.0067 |     560 B |        1.00 |
| &#39;EricksonLopez: ExpressionComposer.And&#39; | 210.1 ns |  0.61 |    0.01 | 0.0052 |     448 B |        0.80 |
| &#39;EricksonLopez: 5-way AND&#39;              | 742.3 ns |  2.17 |    0.04 | 0.0200 |    1736 B |        3.10 |
