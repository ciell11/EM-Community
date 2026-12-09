using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CS2Wire;

internal sealed class WireStore
{
	private readonly string _directory;

	private string _file;

	private bool _dirty;

	internal WireState State { get; private set; }

	internal WireStore(string configPath)
	{
		_directory = Path.Combine(configPath, "CS2Wire");
	}

	internal bool Open(string slot)
	{
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(slot))) + ".json";
		string text2 = Path.Combine(_directory, "careers-v03", text);
		WireState state;
		bool fileExisted = false;
		try
		{
			fileExisted = File.Exists(text2);
			state = fileExisted
				? (JsonSerializer.Deserialize<WireState>(File.ReadAllText(text2)) ?? throw new InvalidDataException("Empty EM Community archive."))
				: new WireState();
		}
		catch (Exception ex) when (ex is JsonException || ex is InvalidDataException)
		{
			string text3 = text2 + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
			try
			{
				File.Move(text2, text3);
				Plugin.Logger.LogWarning($"EM Community preserved an unreadable archive at {text3}: {ex.Message}");
			}
			catch (Exception moveEx) when (moveEx is IOException || moveEx is UnauthorizedAccessException)
			{
				Plugin.Logger.LogWarning($"EM Community could not move unreadable archive {text2}: {moveEx.Message}");
			}
			state = new WireState();
			fileExisted = false;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Plugin.Logger.LogWarning($"EM Community could not read archive {text2}: {ex.Message}");
			_file = text2;
			State = new WireState();
			_dirty = false;
			return false;
		}
		state.Normalize();
		bool dirty = !fileExisted && ImportStatements(state, Path.Combine(_directory, "careers", text));
		_file = text2;
		State = state;
		_dirty = dirty;
		return true;
	}

	internal void ResetState()
	{
		State = new WireState();
		_dirty = true;
	}

	private static bool ImportStatements(WireState state, string legacy)
	{
		if (!File.Exists(legacy))
		{
			return false;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(legacy));
			if (!doc.RootElement.TryGetProperty("Feed", out JsonElement feedElement) || feedElement.ValueKind != JsonValueKind.Array)
			{
				return false;
			}
			foreach (JsonElement current in feedElement.EnumerateArray().TakeLast(300))
			{
				if (current.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				if (!current.TryGetProperty("Category", out JsonElement catEl) || catEl.ValueKind != JsonValueKind.Number || !catEl.TryGetInt32(out int cat) || cat != 3)
				{
					continue;
				}
				if (!current.TryGetProperty("Delivered", out JsonElement delEl) || delEl.ValueKind != JsonValueKind.True)
				{
					continue;
				}
				if (!current.TryGetProperty("Title", out JsonElement titleEl)
					|| !current.TryGetProperty("Day", out JsonElement dayEl)
					|| !current.TryGetProperty("Source", out JsonElement srcEl)
					|| !current.TryGetProperty("Body", out JsonElement bodyEl))
				{
					continue;
				}
				if (!dayEl.TryGetInt32(out int day) || !srcEl.TryGetInt32(out int src))
				{
					continue;
				}
				string text = titleEl.ValueKind == JsonValueKind.String ? (titleEl.GetString() ?? "") : "";
				string body = bodyEl.ValueKind == JsonValueKind.String ? (bodyEl.GetString() ?? "") : "";
				state.Feed.Add(new Article($"legacy:{day}:{text}", day, Desk.Club, (NewsSource)src, text, body, MyClub: true));
			}
			return state.Feed.Count != 0;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidOperationException || ex is KeyNotFoundException)
		{
			Plugin.Logger.LogWarning($"EM Community legacy archive was left in place: {ex.Message}");
			return state.Feed.Count != 0;
		}
	}

	internal void Changed()
	{
		_dirty = true;
	}

	internal void Flush()
	{
		if (!_dirty || State == null || string.IsNullOrEmpty(_file))
		{
			return;
		}
		string tmp = _file + ".tmp";
		try
		{
			string dir = Path.GetDirectoryName(_file);
			if (!string.IsNullOrEmpty(dir))
			{
				Directory.CreateDirectory(dir);
			}
			using (FileStream stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				JsonSerializer.Serialize(stream, State);
				stream.Flush(true);
			}
			File.Move(tmp, _file, true);
			_dirty = false;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			Plugin.Logger.LogWarning($"EM Community archive flush deferred: {ex.Message}");
			try
			{
				if (File.Exists(tmp))
				{
					File.Delete(tmp);
				}
			}
			catch
			{
			}
		}
	}
}
