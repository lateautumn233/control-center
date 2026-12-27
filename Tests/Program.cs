using System.Buffers.Binary;
using WarsawControl.Core;

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}"); if (!ok) failed++; }
static byte[] Words(params uint[] w) { var b = new byte[w.Length * 4]; for (int i = 0; i < w.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(i * 4), w[i]); return b; }

var t0 = new DateTime(2026, 12, 25, 12, 0, 0);
// a Warsaw reading: 3815 mV, 5093 mW in, 301.0 K
var s = BatteryCodec.Status(t0, Words(5, 8359, 3815, 5093), 3010);
Check("charging", s is { Online: true, Charging: true, Discharging: false, CapacityMwh: 8359, VoltageMv: 3815, RateMw: 5093, CurrentMa: 1335 });
Check("temperature", Math.Abs(s.TempC!.Value - 27.85) < 0.01);
Check("negative rate", BatteryCodec.Status(t0, Words(2, 1, 3753, unchecked((uint)-1932)), null) is { RateMw: -1932, Online: false, TempC: null });
Check("unsigned discharge", BatteryCodec.Status(t0, Words(2, 1, 3753, 1932), null).RateMw == -1932);
Check("unknown values", BatteryCodec.Status(t0, Words(1, 0xFFFFFFFF, 0xFFFFFFFF, 0x80000000), 0) is { CapacityMwh: null, VoltageMv: null, RateMw: null, CurrentMa: null, TempC: null });
var info = BatteryCodec.Info(Words(0x80000000, 1, 0x4E4F494C, 33000, 31100, 0, 0, 0, 0), "x", "y");
Check("information", info is { Chemistry: "LION", DesignMwh: 33000, FullMwh: 31100, Cycles: null } && Math.Abs(info.HealthPercent!.Value - 94.24) < 0.01);
Check("relative capacity", BatteryCodec.Info(Words(0xC0000000, 1, 0, 100, 90, 0, 0, 0, 5), "", "") is { DesignMwh: null, FullMwh: null, Cycles: 5 });

BatterySample At(double sec, int mw, int cap = 10000) => new(t0.AddSeconds(sec), mw > 0, mw > 0, mw < 0, cap, 3800, mw, 30);
var h = new History();
for (int i = 0; i <= 60; i++) h.Add(At(i, 10000));
Check("time to full", h.Remaining(20000) is TimeSpan full && Math.Abs(full.TotalHours - 1) < 0.001);
Check("already full", h.Remaining(10000) == null);
h.Add(At(61, -5000));
Check("no forecast right after unplugging", h.Remaining(20000) == null);
for (int i = 62; i <= 80; i++) h.Add(At(i, -5000));
Check("time to empty", h.Remaining(20000) is TimeSpan empty && Math.Abs(empty.TotalHours - 2) < 0.001);
Check("range", h.Last(TimeSpan.FromSeconds(10)).Count() == 11);
for (int i = 81; i < 9000; i++) h.Add(At(i, 1000));
Check("two hours kept", h.Samples.Count is >= 7200 and < 7300);
h.Add(At(-100, 1000));
Check("clock set back", h.Samples.Count == 1);

Check("axis both sides", Axis.Power(-3.6, 9.7) == (-5, 10, 5));
Check("axis idle", Axis.Power(0, 0) is (0, 1, > 0));
Check("csv", CsvLog.Line(s) == "2026-12-25 12:00:00.000,1,1,8359,3815,5093,27.9");
Check("inf name", Devices.Friendly("@oem80.inf,%d%;PMIC GLink") == "PMIC GLink");

byte[] fan = Words(2, 56, 1, 73, 73, 65, 14000, 714, 702, 5, 0, 0, 0x87, 0x20200);
Check("fan status", Fan.Parse(fan) is { Auto: false, Manual: 73, Target: 73, Duty: 65, Rpm: 14000, DisplayOff: false, Latched: false, Problem: null } f && Math.Abs(f.TempC!.Value - 70.2) < 0.01);
Check("fan fault, no temperature", Fan.Parse(Words(2, 56, 0, 0, 51, 0, 0, 0xFFFF8000, 0xFFFF8000, 8, 2, 0xC00000A3, 3, 0)) is { Auto: true, TempC: null, Latched: true, Fault: 2, LastStatus: 0xC00000A3 });
Check("fan other version", Fan.Parse(Words(1, 60, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) == null && Fan.Parse(fan.AsSpan(0, 52)) == null);
Check("fan speed", Fan.Presets.All(p => Fan.Rpm(p.Duty) == p.Rpm) && Fan.Rpm(58) == 13000 && Fan.Rpm(0) == 0);
var curve = FanCurve.Default;
int[] Temps(FanCurve c) => [.. c.Points.Select(p => p.Temp)];
int[] Duties(FanCurve c) => [.. c.Points.Select(p => p.Duty)];
Check("fan curve bytes", curve.Bytes().SequenceEqual(Words(600, 700, 780, 860, 51, 65, 73, 98, 80)) && FanCurve.Parse(curve.Bytes()) is { Hysteresis: 8 } same && same.Points.SequenceEqual(curve.Points) && FanCurve.Parse([]) == null);
Check("fan curve pushes up", curve.Move(0, 90, 80) is var up && Temps(up).SequenceEqual([90, 92, 94, 96]) && Duties(up).SequenceEqual([80, 80, 80, 98]));
Check("fan curve pushes down", curve.Move(3, 20, 60) is var down && Temps(down).SequenceEqual([35, 37, 39, 41]) && Duties(down).SequenceEqual([51, 60, 60, 60]));
Check("fan curve stays in range", curve.Move(0, 200, 0) is var edge && Temps(edge).SequenceEqual([94, 96, 98, 100]) && Duties(edge)[0] == 51 && curve.Points[0].Temp == 60);
Console.WriteLine($"live: fan {Fan.Read()?.ToString() ?? "not present"}");

using var device = new BatteryDevice();
Console.WriteLine($"live: {device.Read()?.ToString() ?? "no battery"}\n      {device.Info}");
var (problems, main) = Devices.Read();
Console.WriteLine($"live: {main.Count} main devices, {problems.Count} with problems");
return failed;
