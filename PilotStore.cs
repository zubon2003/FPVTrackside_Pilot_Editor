using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PilotEditor
{
    /// <summary>
    /// パイロットマスタ（%APPDATA%\FPVTrackside_Pilot_Editor）の読み書きと、
    /// Pilots.json + Photoフォルダのエクスポートを行う。
    /// </summary>
    public class PilotStore
    {
        public string DataDir { get; }
        public string PhotoDir { get; }
        public string MasterPath { get; }
        public string SettingsPath { get; }
        public AppSettings Settings { get; private set; }

        private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true,
        };

        private static readonly UTF8Encoding utf8NoBom = new UTF8Encoding(false);

        public PilotStore()
        {
            DataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FPVTrackside_Pilot_Editor");
            PhotoDir = Path.Combine(DataDir, "Photo");
            MasterPath = Path.Combine(DataDir, "pilots_master.json");
            SettingsPath = Path.Combine(DataDir, "settings.json");
            Directory.CreateDirectory(PhotoDir);
            LoadSettings();
        }

        private void LoadSettings()
        {
            Settings = new AppSettings();
            try
            {
                if (File.Exists(SettingsPath))
                {
                    Settings = JsonSerializer.Deserialize<AppSettings>(
                        File.ReadAllText(SettingsPath), jsonOptions) ?? new AppSettings();
                }
            }
            catch
            {
                // 設定ファイルが壊れていても起動は継続する
            }
        }

        public void SaveSettings()
        {
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, jsonOptions), utf8NoBom);
        }

        /// <summary>eventsフォルダ内のイベント一覧をEvent.jsonから読み取る（最終使用日時の新しい順）</summary>
        public List<TracksideEvent> ListEvents(string eventsDir)
        {
            var result = new List<TracksideEvent>();
            if (!Directory.Exists(eventsDir))
                return result;

            foreach (string dir in Directory.GetDirectories(eventsDir))
            {
                string eventJson = Path.Combine(dir, "Event.json");
                if (!File.Exists(eventJson))
                    continue;

                try
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(eventJson));
                    JsonElement root = doc.RootElement;
                    JsonElement ev;
                    if (root.ValueKind == JsonValueKind.Array)
                    {
                        if (root.GetArrayLength() == 0)
                            continue;
                        ev = root[0];
                    }
                    else
                    {
                        ev = root;
                    }
                    if (ev.ValueKind != JsonValueKind.Object)
                        continue;

                    string name = ev.TryGetProperty("Name", out JsonElement n) ? n.GetString() : null;
                    DateTime lastOpened = default;
                    if (ev.TryGetProperty("LastOpened", out JsonElement lo) && lo.ValueKind == JsonValueKind.String)
                    {
                        DateTime.TryParse(lo.GetString(), out lastOpened);
                    }

                    result.Add(new TracksideEvent
                    {
                        Name = string.IsNullOrWhiteSpace(name) ? "(名称なし)" : name,
                        FolderPath = dir,
                        LastOpened = lastOpened,
                    });
                }
                catch
                {
                    // 読めないイベントはスキップ
                }
            }
            return result.OrderByDescending(e => e.LastOpened).ToList();
        }

        public List<PilotRecord> Load()
        {
            if (!File.Exists(MasterPath))
                return new List<PilotRecord>();

            string json = File.ReadAllText(MasterPath);
            return JsonSerializer.Deserialize<List<PilotRecord>>(json, jsonOptions) ?? new List<PilotRecord>();
        }

        public void Save(IEnumerable<PilotRecord> records)
        {
            string json = JsonSerializer.Serialize(records.ToList(), jsonOptions);
            File.WriteAllText(MasterPath, json, utf8NoBom);
        }

        /// <summary>
        /// 写真ファイルを「パイロット名+元の拡張子」のファイル名でPhotoフォルダにコピーし、
        /// ファイル名を返す。パイロット名が空なら元のファイル名のまま取り込む。
        /// </summary>
        public string AddPhoto(string sourcePath, string pilotName)
        {
            string baseName = SanitizeFileName(pilotName);
            string fileName = string.IsNullOrWhiteSpace(baseName)
                ? Path.GetFileName(sourcePath)
                : baseName + Path.GetExtension(sourcePath);

            string dest = Path.Combine(PhotoDir, fileName);
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourcePath, dest, true);
            }
            return fileName;
        }

        /// <summary>ファイル名に使えない文字を「_」に置き換える</summary>
        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "";

            var sb = new StringBuilder(name.Trim());
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                sb.Replace(c, '_');
            }
            return sb.ToString();
        }

        /// <summary>
        /// チェック済みパイロットを jsonPath に書き出し、写真を outPhotoDir にコピーする。
        /// preserveExistingPilots=true の場合、既存Pilots.jsonにいて今回エクスポートしない
        /// パイロットも残す（過去のレースやRemovedPilotsが参照しているため、
        /// 消すとFPVTracksideがイベントを開けなくなる）。書き出した人数を返す。
        /// </summary>
        public int Export(IEnumerable<PilotRecord> records, string jsonPath, string outPhotoDir,
            bool preserveExistingPilots, out List<string> warnings)
        {
            warnings = new List<string>();
            var selected = records.Where(r => r.Export && !r.IsEmpty).ToList();

            Directory.CreateDirectory(Path.GetDirectoryName(jsonPath));
            Directory.CreateDirectory(outPhotoDir);

            var jsonList = new List<PilotJson>();
            foreach (PilotRecord r in selected)
            {
                if (string.IsNullOrWhiteSpace(r.Name))
                {
                    warnings.Add($"Nameが空の行があります (Phonetic: {r.Phonetic})");
                }

                if (!Guid.TryParse(r.ID, out Guid guid) || guid == Guid.Empty)
                {
                    guid = Guid.NewGuid();
                    r.ID = guid.ToString();
                }

                string photoPathOut = null;
                if (!string.IsNullOrWhiteSpace(r.PhotoPath))
                {
                    string src = Path.Combine(PhotoDir, r.PhotoPath);
                    if (File.Exists(src))
                    {
                        File.Copy(src, Path.Combine(outPhotoDir, r.PhotoPath), true);
                    }
                    else
                    {
                        warnings.Add($"{r.Name}: 写真ファイルが見つかりません ({r.PhotoPath})");
                    }
                    photoPathOut = "Photo\\" + r.PhotoPath;
                }

                jsonList.Add(new PilotJson
                {
                    Name = NullIfEmpty(r.Name),
                    Phonetic = NullIfEmpty(r.Phonetic),
                    FirstName = r.FirstName,
                    LastName = r.LastName,
                    SillyName = r.SillyName,
                    DiscordID = r.DiscordID,
                    VelocidroneUID = r.VelocidroneUID,
                    Aircraft = r.Aircraft,
                    CatchPhrase = r.CatchPhrase,
                    BestResult = r.BestResult,
                    TimingSensitivityPercent = r.TimingSensitivityPercent,
                    PracticePilot = r.PracticePilot,
                    PhotoPath = photoPathOut,
                    VideoFlipped = r.VideoFlipped,
                    VideoMirrored = r.VideoMirrored,
                    ID = guid,
                    ExternalID = r.ExternalID,
                });
            }

            int exportedCount = jsonList.Count;

            // 既存Pilots.jsonの、今回エクスポートしないパイロットを末尾に残す
            if (preserveExistingPilots && File.Exists(jsonPath))
            {
                try
                {
                    var old = JsonSerializer.Deserialize<List<PilotJson>>(File.ReadAllText(jsonPath), jsonOptions)
                        ?? new List<PilotJson>();
                    var newIds = jsonList.Select(p => p.ID).ToHashSet();
                    jsonList.AddRange(old.Where(p => p.ID != Guid.Empty && !newIds.Contains(p.ID)));
                }
                catch (Exception ex)
                {
                    warnings.Add($"既存Pilots.jsonの読み込みに失敗したため、旧パイロットを保持できません ({ex.Message})");
                }
            }

            // 既存のPilots.jsonがあればバックアップを残す
            if (File.Exists(jsonPath))
            {
                File.Copy(jsonPath, jsonPath + ".bak", true);
            }

            string json = JsonSerializer.Serialize(jsonList, jsonOptions);
            File.WriteAllText(jsonPath, json, utf8NoBom);
            return exportedCount;
        }

        /// <summary>
        /// Event.jsonのPilotChannels（パイロット⇔チャンネル割り当て）を書き換える。
        /// エクスポートしたパイロットだけが残り、チャンネル未設定(null)のパイロットは
        /// 既存の割り当てを維持する。イベントで選択されていないチャンネルになる場合は、
        /// イベント内で最もIDの若いチャンネルに置き換える。
        /// </summary>
        public void UpdateEventChannels(string eventJsonPath,
            List<(Guid PilotId, Guid? ChannelId, string Name)> assignments, out List<string> warnings)
        {
            warnings = new List<string>();

            JsonNode root = JsonNode.Parse(File.ReadAllText(eventJsonPath));
            JsonNode ev = root is JsonArray rootArray && rootArray.Count > 0 ? rootArray[0] : root;
            if (ev is not JsonObject evObj)
                throw new InvalidOperationException("Event.jsonの形式を認識できません。");

            // イベントで選択されているチャンネルと、その中で最もIDの若いチャンネル
            var lineup = new List<Guid>();
            if (evObj["Channels"] is JsonArray channelsArray)
            {
                foreach (JsonNode node in channelsArray)
                {
                    if (Guid.TryParse(node?.GetValue<string>(), out Guid g))
                        lineup.Add(g);
                }
            }
            ChannelInfo fallback = lineup
                .Select(ChannelMap.FromGuid)
                .Where(i => i != null)
                .OrderBy(i => i.IdNumber)
                .FirstOrDefault();

            // 既存のPilotChannelsをパイロットIDで引けるようにする
            var existing = new Dictionary<Guid, JsonObject>();
            if (evObj["PilotChannels"] is JsonArray oldArray)
            {
                foreach (JsonNode node in oldArray)
                {
                    if (node is JsonObject pc &&
                        Guid.TryParse(pc["Pilot"]?.GetValue<string>(), out Guid pilotId))
                    {
                        existing[pilotId] = pc;
                    }
                }
            }

            var newArray = new JsonArray();
            foreach ((Guid pilotId, Guid? channelId, string name) in assignments)
            {
                existing.TryGetValue(pilotId, out JsonObject old);

                Guid channel;
                if (channelId.HasValue)
                {
                    channel = channelId.Value;
                }
                else if (old != null && Guid.TryParse(old["Channel"]?.GetValue<string>(), out Guid kept))
                {
                    channel = kept; // チャンネル未設定なら既存の割り当てを維持
                }
                else
                {
                    channel = Guid.Empty;
                }

                // イベントで選択されていないチャンネルは、最もIDの若いチャンネルにする
                if (!lineup.Contains(channel))
                {
                    if (fallback != null)
                    {
                        if (channel != Guid.Empty)
                        {
                            string code = ChannelMap.FromGuid(channel)?.Code ?? channel.ToString();
                            warnings.Add($"{name}: {code} はイベントで選択されていないため {fallback.Code} に変更しました");
                        }
                        else
                        {
                            warnings.Add($"{name}: チャンネル未設定のため {fallback.Code} を割り当てました");
                        }
                        channel = fallback.ID;
                    }
                    else
                    {
                        warnings.Add($"{name}: イベントにチャンネルが設定されていないため割り当てできません");
                        channel = Guid.Empty;
                    }
                }

                string assignmentId = old?["ID"]?.GetValue<string>() ?? Guid.NewGuid().ToString();

                newArray.Add(new JsonObject
                {
                    ["Pilot"] = pilotId.ToString(),
                    ["Channel"] = channel.ToString(),
                    ["ID"] = assignmentId,
                    ["ExternalID"] = old?["ExternalID"]?.GetValue<int>() ?? 0,
                });
            }

            evObj["PilotChannels"] = newArray;
            if (evObj.ContainsKey("PilotsRegistered"))
            {
                evObj["PilotsRegistered"] = assignments.Count;
            }

            // RemovedPilotsを再構築する。新ロスターに居ないパイロット（旧登録者・旧削除者）を
            // 削除済みとして残す。Pilots.jsonに存在しないIDが残るとFPVTracksideが
            // イベントを開けなくなるため、必ずPilots.json内のIDだけにする。
            var exportedIds = assignments.Select(a => a.PilotId).ToHashSet();
            var knownPilots = ReadPilotIds(Path.Combine(Path.GetDirectoryName(eventJsonPath), "Pilots.json"));

            var removedIds = new List<Guid>();
            if (evObj["RemovedPilots"] is JsonArray oldRemoved)
            {
                foreach (JsonNode node in oldRemoved)
                {
                    if (Guid.TryParse(node?.GetValue<string>(), out Guid g))
                        removedIds.Add(g);
                }
            }
            removedIds.AddRange(existing.Keys);

            evObj["RemovedPilots"] = new JsonArray(removedIds
                .Distinct()
                .Where(g => !exportedIds.Contains(g) && knownPilots.Contains(g))
                .Select(g => (JsonNode)g.ToString())
                .ToArray());

            File.Copy(eventJsonPath, eventJsonPath + ".bak", true);
            File.WriteAllText(eventJsonPath, root.ToJsonString(jsonOptions), utf8NoBom);
        }

        /// <summary>Pilots.jsonに含まれる全パイロットIDを読み取る</summary>
        private HashSet<Guid> ReadPilotIds(string pilotsJsonPath)
        {
            var result = new HashSet<Guid>();
            try
            {
                if (File.Exists(pilotsJsonPath))
                {
                    var list = JsonSerializer.Deserialize<List<PilotJson>>(
                        File.ReadAllText(pilotsJsonPath), jsonOptions) ?? new List<PilotJson>();
                    foreach (PilotJson p in list)
                    {
                        if (p.ID != Guid.Empty)
                            result.Add(p.ID);
                    }
                }
            }
            catch
            {
                // 読めない場合は空（RemovedPilotsはすべて除去され、安全側に倒れる）
            }
            return result;
        }

        /// <summary>Event.jsonからパイロットID→チャンネルコードの対応を読み取る（インポート用）</summary>
        public Dictionary<Guid, string> ReadEventChannels(string eventJsonPath)
        {
            var result = new Dictionary<Guid, string>();
            if (!File.Exists(eventJsonPath))
                return result;

            try
            {
                JsonNode root = JsonNode.Parse(File.ReadAllText(eventJsonPath));
                JsonNode ev = root is JsonArray rootArray && rootArray.Count > 0 ? rootArray[0] : root;
                if (ev?["PilotChannels"] is not JsonArray pilotChannels)
                    return result;

                foreach (JsonNode node in pilotChannels)
                {
                    if (node is JsonObject pc &&
                        Guid.TryParse(pc["Pilot"]?.GetValue<string>(), out Guid pilotId) &&
                        Guid.TryParse(pc["Channel"]?.GetValue<string>(), out Guid channelId))
                    {
                        ChannelInfo info = ChannelMap.FromGuid(channelId);
                        if (info != null)
                        {
                            result[pilotId] = info.Code;
                        }
                    }
                }
            }
            catch
            {
                // Event.jsonが読めなくてもパイロットのインポートは続行する
            }
            return result;
        }

        /// <summary>
        /// 既存のPilots.jsonを読み込んでPilotRecordに変換する。
        /// 写真はFPVTracksideの作業ディレクトリ（events\&lt;EventId&gt;\Pilots.jsonの2階層上）を
        /// 基準に探し、見つかればPhotoフォルダへ取り込む。
        /// </summary>
        public List<PilotRecord> ImportPilotsJson(string jsonPath, out List<string> warnings)
        {
            warnings = new List<string>();
            string json = File.ReadAllText(jsonPath);
            var list = JsonSerializer.Deserialize<List<PilotJson>>(json, jsonOptions) ?? new List<PilotJson>();

            string baseDir = Path.GetDirectoryName(Path.GetFullPath(jsonPath));
            string rootDir = Path.GetFullPath(Path.Combine(baseDir, "..", ".."));

            // 同じイベントフォルダのEvent.jsonからチャンネル割り当ても取り込む
            Dictionary<Guid, string> channels = ReadEventChannels(Path.Combine(baseDir, "Event.json"));

            var result = new List<PilotRecord>();
            foreach (PilotJson p in list)
            {
                string fileName = "";
                if (!string.IsNullOrWhiteSpace(p.PhotoPath))
                {
                    fileName = Path.GetFileName(p.PhotoPath);
                    string src = FindImportPhoto(p.PhotoPath, rootDir, baseDir);
                    if (src != null)
                    {
                        try
                        {
                            File.Copy(src, Path.Combine(PhotoDir, fileName), true);
                        }
                        catch (Exception ex)
                        {
                            warnings.Add($"{p.Name}: 写真のコピーに失敗しました ({ex.Message})");
                        }
                    }
                    else
                    {
                        warnings.Add($"{p.Name}: 写真が見つかりません ({p.PhotoPath})");
                    }
                }

                result.Add(new PilotRecord
                {
                    Export = true,
                    Name = p.Name ?? "",
                    Phonetic = p.Phonetic ?? "",
                    Channel = channels.TryGetValue(p.ID, out string channelCode) ? channelCode : "",
                    PhotoPath = fileName,
                    ID = p.ID == Guid.Empty ? "" : p.ID.ToString(),
                    FirstName = p.FirstName,
                    LastName = p.LastName,
                    SillyName = p.SillyName,
                    DiscordID = p.DiscordID,
                    VelocidroneUID = p.VelocidroneUID,
                    Aircraft = p.Aircraft,
                    CatchPhrase = p.CatchPhrase,
                    BestResult = p.BestResult,
                    TimingSensitivityPercent = p.TimingSensitivityPercent,
                    PracticePilot = p.PracticePilot,
                    VideoFlipped = p.VideoFlipped,
                    VideoMirrored = p.VideoMirrored,
                    ExternalID = p.ExternalID,
                });
            }
            return result;
        }

        private static string FindImportPhoto(string photoPath, string rootDir, string baseDir)
        {
            if (Path.IsPathRooted(photoPath))
                return File.Exists(photoPath) ? photoPath : null;

            foreach (string candidate in new[]
            {
                Path.Combine(rootDir, photoPath),
                Path.Combine(baseDir, photoPath),
                Path.Combine(rootDir, "pilots", Path.GetFileName(photoPath)),
            })
            {
                if (File.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        private static string NullIfEmpty(string value) =>
            string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
