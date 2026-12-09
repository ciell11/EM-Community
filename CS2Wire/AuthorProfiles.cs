using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CS2Wire;

internal static class AuthorProfiles
{
	private sealed record Profile(string Name, string Mark, uint Palette, string Portrait = "");

	private static readonly Profile[] Profiles = new Profile[38]
	{
		new Profile("KRL", "KRL", 4611221u),
		new Profile("OverDrive", "OD", 9193554u),
		new Profile("harumi", "H", 7955094u),
		new Profile("NeL", "NL", 3632262u),
		new Profile("Alejandro Gomis", "AG", 4611979u),
		new Profile("Pimp", "P", 9923911u),
		new Profile("SHOKE", "SH", 4550498u),
		new Profile("RETAKE NEWS", "RN", 5071014u),
		new Profile("Bleh", "BL", 4351104u),
		new Profile("deko", "DK", 7692419u),
		new Profile("StRoGo", "ST", 9325957u, "WW__StRoGo.jpg"),
		new Profile("m3wsu", "M3", 5536353u, "m3wsu.jpg"),
		new Profile("chopper", "CH", 5400701u),
		new Profile("DRAFT5", "D5", 5588613u),
		new Profile("Dust2", "D2", 7755853u),
		new Profile("fl0m", "FL", 4946049u),
		new Profile("kassad", "KS", 8405076u),
		new Profile("launders", "LN", 4088196u),
		new Profile("Mauisnake", "MS", 8276037u),
		new Profile("ohnePixel", "OP", 8935243u),
		new Profile("SPUNJ", "SP", 3893374u),
		new Profile("striker", "SR", 5334912u),
		new Profile("YNk", "YK", 6250378u),
		new Profile("Zeus", "ZS", 7241388u, "Zeus.jpg"),
		new Profile("Marsel", "MR", 8701819u),
		new Profile("Thorin", "TH", 10173521u),
		new Profile("Evelone", "EV", 6582473u),
		new Profile("CS3NEWS", "C3", 6460827u),
		new Profile("Freya", "FR", 5868448u),
		new Profile("BanKs", "BK", 5722252u),
		new Profile("Machine", "MC", 6651761u),
		new Profile("Scrawny", "SC", 9523547u),
		new Profile("Hawka", "HK", 5086801u),
		new Profile("steel", "SL", 6778016u, "Without_a_Roof__steel.jpg"),
		new Profile("voo", "VO", 7567432u),
		new Profile("n0thing", "N0", 6537648u, "n0thing.jpg"),
		new Profile("Shadowkek", "SK", 6320078u),
		new Profile("Mokrivskyi", "MK", 5333889u)
	};

	internal static bool Virtual(Article article)
	{
		if (article?.SenderId != "DRAFT5")
		{
			string text = article?.SenderKind;
			return text == "insider" || text == "analyst" || text == "streamer" || text == "media" || text == "creator";
		}
		return false;
	}

	internal static string Name(Article article)
	{
		return Canonical(article?.SenderId);
	}

	internal static string Canonical(string name)
	{
		if (name == "Ретейк" || name == "RETAKE")
		{
			return "RETAKE NEWS";
		}
		return name ?? "";
	}

	internal static string Slug(string name)
	{
		if (Canonical(name) == "RETAKE NEWS")
		{
			return "retake";
		}
		StringBuilder sb = new StringBuilder();
		string text = (name ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z'))
			{
				sb.Append(c);
			}
			else if (c == ' ')
			{
				sb.Append('-');
			}
		}
		return sb.Length != 0 ? sb.ToString() : "desk";
	}

	internal static string Address(string name)
	{
		return Slug(name) + "@emwire.example";
	}

	private static Profile Find(string name)
	{
		string canonical = Canonical(name);
		return Profiles.FirstOrDefault(p => p.Name.Equals(canonical, StringComparison.OrdinalIgnoreCase));
	}

	internal static string Mark(string name)
	{
		Profile profile = Find(name);
		if (profile != null)
		{
			return profile.Mark;
		}
		if (!string.IsNullOrWhiteSpace(name))
		{
			string trimmed = name.Trim();
			return trimmed.Substring(0, Math.Min(trimmed.Length, 2)).ToUpperInvariant();
		}
		return "EM";
	}

	internal static Color ColorFor(string name)
	{
		uint num = Find(name)?.Palette ?? 4613240u;
		return new Color32((byte)(num >> 16), (byte)(num >> 8), (byte)num, byte.MaxValue);
	}

	internal static string PortraitFile(string name)
	{
		return Find(name)?.Portrait ?? "";
	}
}
