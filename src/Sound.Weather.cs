using System;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) The weather's sounds, all made in code (never recorded audio): rain (band-passed noise near 2.5 kHz with drip
// ticks) and wind (band-passed pink noise with gusts, for snow, blizzards and sandstorms) as seamless 8 s loops; thunder
// (low-passed brown noise, 2-5 s with swells, and a crack on top when it's under 120 blocks away). They play on their own bus
// (into the effects bus, so underwater still muffles them); indoors it goes through a low-pass down to 500 Hz and up to 12 dB
// quieter. The loops fade in and out over 3 s. They follow the master and block volumes.
public partial class Sound
{
	AudioStreamWav rainLoopWav, windLoopWav; AudioStreamWav[] thunderWav, crackWav; volatile bool weatherReady;
	AudioStreamPlayer rainLoop, windLoop; float rainLvl, windLvl, rainWantLvl, windWantLvl, weatherIndoors;
	int weatherBus = -1; AudioEffectLowPassFilter weatherMuffle;

	void BuildWeatherSounds()
	{
		rainLoopWav = LoopWav(RainLoop(Rng(71000)));
		windLoopWav = LoopWav(WindLoop(Rng(72000)));
		thunderWav = new AudioStreamWav[VARIANTS]; crackWav = new AudioStreamWav[VARIANTS];
		for (int v = 0; v < VARIANTS; v++) { thunderWav[v] = Wav(ThunderRoll(Rng(73000 + v * 53))); crackWav[v] = Wav(ThunderCrack(Rng(74000 + v * 59))); }
		weatherReady = true;
	}
	// a loop of n samples from a longer buffer: its last half second crossfaded into its start (as the river's)
	static float[] Seamless(float[] raw, int n, double peak)
	{
		int x = raw.Length - n; var o = new float[n];
		for (int i = 0; i < n; i++) o[i] = raw[i];
		for (int i = 0; i < x; i++) { double t = (double)i / x; o[i] = (float)(raw[i] * Math.Sqrt(t) + raw[n + i] * Math.Sqrt(1 - t)); }
		double m = 0; for (int i = 0; i < n; i++) m = Math.Max(m, Math.Abs(o[i]));
		double s = m > 0 ? peak / m : 0; for (int i = 0; i < n; i++) o[i] = (float)(o[i] * s);
		return o;
	}
	static void EvenLoudness(float[] b, double rms)
	{
		double e = 0; foreach (float v in b) e += (double)v * v;
		double k = e > 0 ? rms / Math.Sqrt(e / b.Length) : 0; for (int i = 0; i < b.Length; i++) b[i] = (float)(b[i] * k);
	}
	// rain: a hiss of noise near 2.5 kHz, gently swelling, with drips ticking all over it
	static float[] RainLoop(Func<double> r)
	{
		int n = SR * 8, x = SR / 2; var raw = new float[n + x];
		for (int i = 0; i < raw.Length; i++) raw[i] = (float)(r() * 2 - 1);
		Filter(raw, "bp", 2500, 0.55); Filter(raw, "lp", 6000, 0.7); EvenLoudness(raw, 0.22);
		double ph = r() * Math.PI * 2;
		for (int i = 0; i < raw.Length; i++) raw[i] = (float)(raw[i] * (0.85 + 0.15 * Math.Sin(2 * Math.PI * i / n * 2 + ph)));
		for (int j = 0; j < 900; j++) Ring(raw, 1800 + r() * 4200, 0.0015 + r() * 0.003, 0.05 + r() * 0.12, r() * (n + x - SR * 0.03) / SR);
		return Seamless(raw, n, 0.6);
	}
	// wind: pink noise, band-passed low, in gusts that come and go (whole cycles in the 8 s, so it loops)
	static float[] WindLoop(Func<double> r)
	{
		int n = SR * 8, x = SR / 2; var raw = new float[n + x];
		double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;   // (Paul Kellet's pink-noise filter)
		for (int i = 0; i < raw.Length; i++)
		{
			double w = r() * 2 - 1;
			b0 = 0.99886 * b0 + w * 0.0555179; b1 = 0.99332 * b1 + w * 0.0750759; b2 = 0.96900 * b2 + w * 0.1538520; b3 = 0.86650 * b3 + w * 0.3104856;
			b4 = 0.55000 * b4 + w * 0.5329522; b5 = -0.7616 * b5 - w * 0.0168980; raw[i] = (float)((b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362) * 0.11); b6 = w * 0.115926;
		}
		Filter(raw, "bp", 420, 0.45); Filter(raw, "lp", 1400, 0.7); EvenLoudness(raw, 0.25);
		double p1 = r() * 6.3, p2 = r() * 6.3, p3 = r() * 6.3;
		for (int i = 0; i < raw.Length; i++)
		{
			double t = (double)i / n;
			double g = 0.55 + 0.25 * Math.Sin(2 * Math.PI * t + p1) + 0.15 * Math.Sin(2 * Math.PI * 3 * t + p2) + 0.08 * Math.Sin(2 * Math.PI * 7 * t + p3);
			raw[i] = (float)(raw[i] * Math.Max(0.1, g));
		}
		return Seamless(raw, n, 0.6);
	}
	// thunder: brown noise low-passed, rolling 2-5 s in two or three swells
	static float[] ThunderRoll(Func<double> r)
	{
		double len = 2 + r() * 3; var o = Buf(len + 0.2); double br = 0;
		for (int i = 0; i < o.Length; i++) { br = (br + (r() * 2 - 1) * 0.02) * 0.998; o[i] = (float)br; }
		Filter(o, "lp", 180, 0.7); Filter(o, "hp", 25, 0.7);
		int swells = 2 + (int)(r() * 2); var at = new double[swells]; var amp = new double[swells];
		for (int s = 0; s < swells; s++) { at[s] = (s == 0 ? 0.08 : r() * len * 0.7); amp[s] = s == 0 ? 1 : 0.5 + r() * 0.5; }
		for (int i = 0; i < o.Length; i++)
		{
			double t = (double)i / SR, env = 0;
			for (int s = 0; s < swells; s++) { double d = t - at[s]; env += amp[s] * (d < 0 ? Math.Exp(-d * d / 0.004) : Math.Exp(-d / (0.35 + 0.25 * s))); }
			o[i] = (float)(o[i] * env * Math.Min(1, t / 0.03));
		}
		return Finish(o, 0.85);
	}
	// the crack of a near strike: a sharp high burst
	static float[] ThunderCrack(Func<double> r)
	{
		var o = Buf(0.5);
		for (int i = 0; i < o.Length; i++) { double t = (double)i / SR; o[i] = (float)((r() * 2 - 1) * Math.Exp(-t / 0.05) * Math.Min(1, t / 0.002)); }
		Filter(o, "hp", 900, 0.7); Filter(o, "lp", 6000, 0.7);
		return Finish(o, 0.8);
	}

	void WeatherBus()
	{
		if (weatherBus >= 0) return;
		weatherBus = AudioServer.BusCount; AudioServer.AddBus(); AudioServer.SetBusName(weatherBus, "Weather"); AudioServer.SetBusSend(weatherBus, "Sfx");
		weatherMuffle = new AudioEffectLowPassFilter { CutoffHz = 20000 }; AudioServer.AddBusEffect(weatherBus, weatherMuffle);
	}
	// how loud the rain and the wind are wanted (0-1), and how indoors you are (0-1): every frame
	public void WeatherSound(float rain, float wind, float indoors)
	{
		float k = Muted ? 0 : Levels["master"] * Levels["block"];
		rainWantLvl = Math.Clamp(rain, 0, 1) * 0.55f * k; windWantLvl = Math.Clamp(wind, 0, 1) * 0.5f * k; weatherIndoors = Math.Clamp(indoors, 0, 1);
		if (rainLoop == null && weatherReady && (rainWantLvl > 0 || windWantLvl > 0))
		{
			WeatherBus();
			rainLoop = new AudioStreamPlayer { Stream = rainLoopWav, Bus = "Weather", VolumeDb = -80 }; AddChild(rainLoop); rainLoop.Play();
			windLoop = new AudioStreamPlayer { Stream = windLoopWav, Bus = "Weather", VolumeDb = -80 }; AddChild(windLoop); windLoop.Play();
		}
	}
	// a thunderclap dist blocks away (already delayed by how far the sound has come): quieter far off, with a crack when near
	public void Thunder(float dist)
	{
		Heard?.Invoke("thunder:say");
		float k = Muted ? 0 : Levels["master"] * Levels["block"];
		if (!weatherReady || k <= 0) return;
		WeatherBus();
		float vol = 0.9f * Math.Clamp(1 - dist / 420, 0.2f, 1) * k;
		void One(AudioStreamWav w, float v, float rate)
		{
			var p = new AudioStreamPlayer { Stream = w, Bus = "Weather", VolumeDb = Mathf.LinearToDb(Math.Max(1e-5f, v)), PitchScale = rate };
			AddChild(p); p.Finished += p.QueueFree; p.Play();
		}
		One(thunderWav[rnd.Next(VARIANTS)], vol, 0.85f + (float)rnd.NextDouble() * 0.3f);
		if (dist < 120) One(crackWav[rnd.Next(VARIANTS)], vol * (1 - dist / 120), 0.9f + (float)rnd.NextDouble() * 0.2f);
	}
	public float RainLevel => rainLvl; public float WindLevel => windLvl;   // (tests)
	void TickWeatherSound(float dt)
	{
		if (rainLoop == null) return;
		rainLvl = Mathf.MoveToward(rainLvl, rainWantLvl, dt / 3); windLvl = Mathf.MoveToward(windLvl, windWantLvl, dt / 3);   // (3 s fades)
		rainLoop.VolumeDb = Mathf.LinearToDb(Math.Max(1e-5f, rainLvl)); windLoop.VolumeDb = Mathf.LinearToDb(Math.Max(1e-5f, windLvl));
		float want = 20000 * MathF.Pow(500 / 20000f, weatherIndoors);   // (indoors: down to 500 Hz, and 12 dB quieter)
		weatherMuffle.CutoffHz += (want - weatherMuffle.CutoffHz) * Math.Min(1, dt * 4);
		AudioServer.SetBusVolumeDb(weatherBus, -12 * weatherIndoors);
	}
}
