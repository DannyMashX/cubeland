using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (Beta 0.1.7.0) the Credits page, from the main menu: data/credits.txt, the one source web's game and the website's credits page
// are made from too (so the words are the same everywhere): "# " a heading, ": " a sub-heading, "- " an item, "  - " an item in a
// list inside the item before it, any other line a paragraph of its own; blank lines mean nothing. Under it, "License texts": the
// full texts that ship with this edition (Godot's own and the parts Godot includes, from the engine itself; .NET's, from licenses/;
// the WebRTC plugin's and its parts', from addons/webrtc_native/), built when first opened, in the engine's plain font (the pixel
// font has no quote marks, and a license is shown word for word).
public partial class Main
{
	Control creditsPanel, licensesPanel;
	VBoxContainer licensesList;
	ScrollContainer creditsScroll, licensesScroll;
	static readonly Color CreditsGold = Color.FromHtml("#ffd27a");   // (web's colour for the headings)
	const int CreditsW = 600, CreditsH = 250;
	static string ReadRes(string path) { using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read); return f?.GetAsText() ?? ""; }

	(ScrollContainer, VBoxContainer) CreditsBox()
	{
		var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(CreditsW, CreditsH), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; list.AddThemeConstantOverride("separation", 4);
		scroll.AddChild(list);
		return (scroll, list);
	}
	static Label Wrapped(string t, int width, float alpha = 1, Color? color = null)
	{
		var l = Text(t, 14, alpha); l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.CustomMinimumSize = new Vector2(width, 0);
		if (color is { } c) l.AddThemeColorOverride("font_color", c);
		return l;
	}
	// a list item: its mark, and the words wrapping beside it
	static Control Item(string mark, string t, int indent)
	{
		var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 0);
		row.AddChild(new Control { CustomMinimumSize = new Vector2(indent, 0) });
		var m = Text(mark, 14, 0.9f); m.CustomMinimumSize = new Vector2(18, 0); m.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin; row.AddChild(m);
		row.AddChild(Wrapped(t, CreditsW - 24 - indent - 18, 0.9f));
		return row;
	}

	void BuildCredits()
	{
		creditsPanel = Backdrop(0.5f);
		var b = Centered(creditsPanel, true);
		b.AddChild(Text("Credits", 20));
		var (scroll, list) = CreditsBox(); creditsScroll = scroll; b.AddChild(scroll);
		bool first = true;
		foreach (var raw in ReadRes("res://data/credits.txt").Replace("\r", "").Split('\n'))
		{
			if (raw.Trim().Length == 0) continue;
			if (raw.StartsWith("# "))
			{
				if (!first) list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
				list.AddChild(Wrapped(raw[2..], CreditsW - 24, 1, CreditsGold));
			}
			else if (raw.StartsWith(": ")) list.AddChild(Wrapped(raw[2..], CreditsW - 24, 0.7f));
			else if (raw.StartsWith("  - ")) list.AddChild(Item("-", raw[4..], 36));
			else if (raw.StartsWith("- ")) list.AddChild(Item("•", raw[2..], 12));
			else list.AddChild(Wrapped(raw, CreditsW - 24, 0.9f));
			first = false;
		}
		var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; row.AddThemeConstantOverride("separation", 10);
		row.AddChild(Btn("License texts", ShowLicenses, 220));
		row.AddChild(Btn("Back", () => creditsPanel.Visible = false, 160));
		b.AddChild(row);
	}
	// the text box as tall as the window allows (the title and the buttons round it take about 210)
	void FitBox(ScrollContainer s) => s.CustomMinimumSize = new Vector2(CreditsW, Math.Clamp((int)GetViewport().GetVisibleRect().Size.Y - 210, CreditsH, 560));
	void ShowCredits() { FitBox(creditsScroll); creditsScroll.ScrollVertical = 0; creditsPanel.Visible = true; }

	void ShowLicenses()
	{
		if (licensesPanel == null) BuildLicenses();
		FitBox(licensesScroll); licensesScroll.ScrollVertical = 0; licensesPanel.Visible = true;
	}
	// every license text this edition ships with, in order: (heading, text)
	public static List<(string head, string text)> LicenseTexts()
	{
		var all = new List<(string, string)> { ("Godot Engine: MIT License", Engine.GetLicenseText()) };
		var parts = new List<string>();
		foreach (var c in Engine.GetCopyrightInfo())
		{
			string name = c["name"].AsString(); if (name == "Godot Engine") continue;
			foreach (var p in c["parts"].AsGodotArray<Godot.Collections.Dictionary>())
				parts.Add($"{name}: {p["license"].AsString()}. Copyright (c) {string.Join("; ", p["copyright"].AsStringArray())}");
		}
		all.Add(("The third-party parts Godot includes", string.Join("\n", parts)));
		var info = Engine.GetLicenseInfo();
		foreach (var key in info.Keys) all.Add(("License: " + key.AsString(), info[key].AsString()));
		all.Add((".NET: MIT License", ReadRes("res://licenses/dotnet-LICENSE.txt")));
		all.Add((".NET: third-party notices", ReadRes("res://licenses/dotnet-THIRD-PARTY-NOTICES.txt")));
		foreach (var (head, file) in new[] {
			("WebRTC plugin for Godot (webrtc-native): MIT License", "webrtc-native"), ("libdatachannel: Mozilla Public License 2.0", "libdatachannel"),
			("libjuice: Mozilla Public License 2.0", "libjuice"), ("libsrtp: BSD 3-Clause", "libsrtp"), ("Mbed TLS: Apache License 2.0", "mbedtls"),
			("plog: MIT License", "plog"), ("usrsctp: BSD 3-Clause", "usrsctp") })
			all.Add((head, ReadRes("res://addons/webrtc_native/LICENSE." + file)));
		return all.Select(a => (a.Item1, a.Item2.Replace("\r", "").Trim('\n'))).ToList();
	}
	void BuildLicenses()
	{
		licensesPanel = Backdrop(0.6f);
		var b = Centered(licensesPanel, true);
		b.AddChild(Text("License texts", 20));
		var (scroll, list) = CreditsBox(); licensesScroll = scroll; licensesList = list; b.AddChild(scroll);
		var plain = ThemeDB.FallbackFont;
		foreach (var (head, text) in LicenseTexts())
		{
			list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
			var h = new Label { Text = head, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(CreditsW - 24, 0) };
			h.AddThemeFontOverride("font", plain); h.AddThemeFontSizeOverride("font_size", 14); h.AddThemeColorOverride("font_color", CreditsGold);
			list.AddChild(h);
			var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(CreditsW - 24, 0), Modulate = new Color(1, 1, 1, 0.9f) };
			l.AddThemeFontOverride("font", plain); l.AddThemeFontSizeOverride("font_size", 12);
			list.AddChild(l);
		}
		var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; b.AddChild(row);
		row.AddChild(Btn("Back", () => licensesPanel.Visible = false, 160));
	}

	// (test) --creditscheck: every character of the credits text is one the pixel font has; every license text is there
	void CreditsCheck()
	{
		string t = ReadRes("res://data/credits.txt");
		var missing = t.Where(ch => ch != '\n' && !Skin.Font.HasChar(ch)).Distinct().ToList();
		GD.Print($"CREDITSCHECK credits.txt {t.Length} chars, {t.Split('\n').Length - 1} lines; letters the pixel font lacks: {(missing.Count == 0 ? "none" : string.Join(" ", missing.Select(ch => $"U+{(int)ch:X4}")))}");
		foreach (var (head, text) in LicenseTexts()) GD.Print($"CREDITSCHECK license {head}: {text.Length} chars{(text.Length < 200 ? " (TOO SHORT?)" : "")}");
	}
}
