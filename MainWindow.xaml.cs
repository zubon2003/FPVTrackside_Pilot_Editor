using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PilotEditor
{
    public partial class MainWindow : Window
    {
        // グリッドの列順。DataGrid.Columnsの定義順と一致させること
        private const int ColExport = 0;
        private const int ColName = 1;
        private const int ColPhonetic = 2;
        private const int ColChannel = 3;
        private const int ColPhoto = 4;
        private const int ColId = 5;

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
        private static readonly string[] MediaExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".mp4", ".wmv", ".mkv" };

        private readonly PilotStore store = new PilotStore();
        private readonly ObservableCollection<PilotRecord> pilots = new ObservableCollection<PilotRecord>();
        private bool dirty;

        public MainWindow()
        {
            InitializeComponent();

            foreach (PilotRecord record in store.Load())
            {
                pilots.Add(record);
                record.PropertyChanged += Record_PropertyChanged;
            }

            pilots.CollectionChanged += Pilots_CollectionChanged;
            dataGrid.ItemsSource = pilots;
            UpdateStatus();
        }

        // ---------------- 変更追跡 ----------------

        private void Pilots_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (PilotRecord record in e.NewItems.OfType<PilotRecord>())
                {
                    record.PropertyChanged += Record_PropertyChanged;
                }
            }
            if (e.OldItems != null)
            {
                foreach (PilotRecord record in e.OldItems.OfType<PilotRecord>())
                {
                    record.PropertyChanged -= Record_PropertyChanged;
                }
            }
            SetDirty();
        }

        private void Record_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            SetDirty();
            if (e.PropertyName == nameof(PilotRecord.PhotoPath) && ReferenceEquals(sender, CurrentRecord))
            {
                UpdatePreview();
            }
        }

        private void SetDirty()
        {
            dirty = true;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            int total = pilots.Count(p => !p.IsEmpty);
            int selected = pilots.Count(p => p.Export && !p.IsEmpty);
            statusText.Text = $"パイロット: {total}名 / 出力対象: {selected}名   データ: {store.DataDir}";
            Title = "FPVTrackside Pilot Editor" + (dirty ? " *" : "");
        }

        private PilotRecord CurrentRecord =>
            (dataGrid.CurrentItem as PilotRecord) ?? (dataGrid.SelectedItem as PilotRecord);

        private List<PilotRecord> SelectedRecords()
        {
            var records = dataGrid.SelectedCells
                .Select(c => c.Item)
                .OfType<PilotRecord>()
                .Distinct()
                .ToList();

            if (records.Count == 0 && CurrentRecord != null)
            {
                records.Add(CurrentRecord);
            }
            return records;
        }

        // ---------------- 行操作 ----------------

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            var record = new PilotRecord();
            pilots.Add(record);
            dataGrid.SelectedItem = record;
            dataGrid.ScrollIntoView(record);
        }

        private void DeleteRows_Click(object sender, RoutedEventArgs e)
        {
            List<PilotRecord> targets = SelectedRecords();
            if (targets.Count == 0)
                return;

            MessageBoxResult result = MessageBox.Show(
                $"{targets.Count}行を削除しますか？", "確認",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
                return;

            foreach (PilotRecord record in targets)
            {
                pilots.Remove(record);
            }
        }

        private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveCurrent(-1);
        private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveCurrent(+1);

        private void MoveCurrent(int direction)
        {
            PilotRecord record = CurrentRecord;
            if (record == null)
                return;

            int index = pilots.IndexOf(record);
            int newIndex = index + direction;
            if (index < 0 || newIndex < 0 || newIndex >= pilots.Count)
                return;

            pilots.Move(index, newIndex);
            dataGrid.SelectedItem = record;
            dataGrid.ScrollIntoView(record);
        }

        private void CheckAll_Click(object sender, RoutedEventArgs e) => SetAllExport(true);
        private void UncheckAll_Click(object sender, RoutedEventArgs e) => SetAllExport(false);

        private void SetAllExport(bool value)
        {
            foreach (PilotRecord record in pilots)
            {
                record.Export = value;
            }
        }

        // ---------------- 写真 ----------------

        private void SetPhoto_Click(object sender, RoutedEventArgs e)
        {
            PilotRecord record = CurrentRecord;
            if (record == null)
            {
                MessageBox.Show("写真を設定する行を選択してください。", "写真を設定",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = "写真/映像ファイルを選択",
                Filter = "画像/動画|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.wmv;*.mkv|すべてのファイル|*.*",
            };
            if (dialog.ShowDialog(this) != true)
                return;

            record.PhotoPath = store.AddPhoto(dialog.FileName, record.Name);
            UpdatePreview();
        }

        private void ClearPhoto_Click(object sender, RoutedEventArgs e)
        {
            foreach (PilotRecord record in SelectedRecords())
            {
                record.PhotoPath = "";
            }
            UpdatePreview();
        }

        private void DataGrid_CurrentCellChanged(object sender, EventArgs e)
        {
            UpdatePreview();
        }

        // ---------------- ドラッグ&ドロップ ----------------

        private void DataGrid_DragOver(object sender, DragEventArgs e)
        {
            // Nameが入力済みの行の上だけドロップを受け付ける
            e.Effects = DragDropEffects.None;
            if (GetDroppedMediaFiles(e).Count > 0)
            {
                var row = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject);
                if (row?.Item is PilotRecord record && !string.IsNullOrWhiteSpace(record.Name))
                {
                    e.Effects = DragDropEffects.Copy;
                }
            }
            e.Handled = true;
        }

        /// <summary>グリッドへのドロップ。落とした行に写真を設定。複数ファイルは下の行へ順に設定</summary>
        private void DataGrid_Drop(object sender, DragEventArgs e)
        {
            List<string> files = GetDroppedMediaFiles(e);
            if (files.Count == 0)
                return;
            e.Handled = true;

            var row = FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject);
            if (!(row?.Item is PilotRecord target) || string.IsNullOrWhiteSpace(target.Name))
            {
                MessageBox.Show("Nameが入力されている行にドロップしてください。",
                    "写真を設定", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int startIndex = pilots.IndexOf(target);
            PilotRecord last = null;
            int assigned = 0;
            for (int i = 0; i < files.Count; i++)
            {
                int rowIndex = startIndex + i;
                if (rowIndex >= pilots.Count)
                    break;

                PilotRecord record = pilots[rowIndex];
                if (string.IsNullOrWhiteSpace(record.Name))
                    break;

                record.PhotoPath = store.AddPhoto(files[i], record.Name);
                last = record;
                assigned++;
            }

            if (last != null)
            {
                dataGrid.SelectedItem = last;
                dataGrid.CurrentItem = last;
                dataGrid.ScrollIntoView(last);
            }
            UpdatePreview();

            if (assigned < files.Count)
            {
                MessageBox.Show(
                    $"{files.Count - assigned}個のファイルは設定されませんでした。\n" +
                    "（Nameが空の行、または行が足りません）",
                    "写真を設定", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>プレビュー欄へのドロップ。選択中のパイロットに設定（先頭の1ファイルのみ）</summary>
        private void Preview_DragOver(object sender, DragEventArgs e)
        {
            PilotRecord record = CurrentRecord;
            e.Effects = GetDroppedMediaFiles(e).Count > 0 &&
                        record != null && !string.IsNullOrWhiteSpace(record.Name)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            e.Handled = true;
        }

        private void Preview_Drop(object sender, DragEventArgs e)
        {
            List<string> files = GetDroppedMediaFiles(e);
            if (files.Count == 0)
                return;
            e.Handled = true;

            PilotRecord record = CurrentRecord;
            if (record == null || string.IsNullOrWhiteSpace(record.Name))
            {
                MessageBox.Show("Nameが入力されている行を選択してから、ここにドロップしてください。",
                    "写真を設定", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            record.PhotoPath = store.AddPhoto(files[0], record.Name);
            UpdatePreview();
        }

        private static List<string> GetDroppedMediaFiles(DragEventArgs e)
        {
            var result = new List<string>();
            if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                result.AddRange(paths
                    .Where(p => File.Exists(p) &&
                                MediaExtensions.Contains(Path.GetExtension(p).ToLowerInvariant()))
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
            }
            return result;
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T match)
                    return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void UpdatePreview()
        {
            PilotRecord record = CurrentRecord;
            previewImage.Source = null;

            if (record == null || string.IsNullOrWhiteSpace(record.PhotoPath))
            {
                previewLabel.Text = "";
                return;
            }

            string path = Path.Combine(store.PhotoDir, record.PhotoPath);
            if (!File.Exists(path))
            {
                previewLabel.Text = record.PhotoPath + "\n（ファイルがPhotoフォルダにありません）";
                return;
            }

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ImageExtensions.Contains(ext))
            {
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(path);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    previewImage.Source = bitmap;
                    previewLabel.Text = record.PhotoPath;
                }
                catch (Exception ex)
                {
                    previewLabel.Text = record.PhotoPath + "\n（読み込みエラー: " + ex.Message + "）";
                }
            }
            else
            {
                previewLabel.Text = record.PhotoPath + "\n（動画ファイル：プレビューなし）";
            }
        }

        // ---------------- Excel貼り付け ----------------

        private void DataGridPaste_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (!Clipboard.ContainsText())
                return;

            var lines = Clipboard.GetText().Replace("\r\n", "\n").Split('\n').ToList();
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }
            if (lines.Count == 0)
                return;

            // 貼り付け開始位置：カレントセル（未選択や新規行プレースホルダなら末尾にName列から）
            int startRow = pilots.Count;
            int startCol = ColName;
            if (dataGrid.CurrentCell.IsValid && dataGrid.CurrentCell.Column != null)
            {
                startCol = dataGrid.CurrentCell.Column.DisplayIndex;
                if (dataGrid.CurrentCell.Item is PilotRecord current)
                {
                    int index = pilots.IndexOf(current);
                    if (index >= 0)
                        startRow = index;
                }
            }

            var rejectedChannels = new List<string>();
            for (int r = 0; r < lines.Count; r++)
            {
                string[] cells = lines[r].Split('\t');
                int rowIndex = startRow + r;
                while (rowIndex >= pilots.Count)
                {
                    pilots.Add(new PilotRecord());
                }

                PilotRecord record = pilots[rowIndex];
                for (int c = 0; c < cells.Length; c++)
                {
                    SetCellValue(record, startCol + c, cells[c], rejectedChannels);
                }
            }

            dataGrid.Items.Refresh();
            UpdateStatus();
            e.Handled = true;

            if (rejectedChannels.Count > 0)
            {
                MessageBox.Show(
                    "存在しないチャンネルは無視されました: " + string.Join(", ", rejectedChannels.Distinct()),
                    "貼り付け", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static void SetCellValue(PilotRecord record, int columnIndex, string value, List<string> rejectedChannels)
        {
            switch (columnIndex)
            {
                case ColExport:
                    record.Export = ParseBool(value);
                    break;
                case ColName:
                    record.Name = value.Trim();
                    break;
                case ColPhonetic:
                    record.Phonetic = value.Trim();
                    break;
                case ColChannel:
                    value = value.Trim();
                    if (value.Length == 0 || ChannelMap.TryParse(value, out _))
                        record.Channel = value;
                    else
                        rejectedChannels.Add(value);
                    break;
                case ColPhoto:
                    // パス付きで貼られてもファイル名だけ保持する
                    record.PhotoPath = Path.GetFileName(value.Trim());
                    break;
                case ColId:
                    record.ID = value.Trim();
                    break;
            }
        }

        private static bool ParseBool(string value)
        {
            value = value.Trim().ToLowerInvariant();
            return value == "true" || value == "1" || value == "○" || value == "yes" || value == "y";
        }

        // ---------------- 保存・エクスポート ----------------

        private void SaveCommand_Executed(object sender, ExecutedRoutedEventArgs e) => SaveMaster();
        private void Save_Click(object sender, RoutedEventArgs e) => SaveMaster();

        private bool SaveMaster()
        {
            dataGrid.CommitEdit(DataGridEditingUnit.Row, true);

            // 完全に空の行を除去し、空のIDにUUIDを採番する
            foreach (PilotRecord record in pilots.Where(p => p.IsEmpty).ToList())
            {
                pilots.Remove(record);
            }
            foreach (PilotRecord record in pilots)
            {
                if (!Guid.TryParse(record.ID, out Guid guid) || guid == Guid.Empty)
                {
                    record.ID = Guid.NewGuid().ToString();
                }
            }

            try
            {
                store.Save(pilots);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存に失敗しました:\n" + ex.Message, "保存",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            dirty = false;
            UpdateStatus();
            return true;
        }

        private bool PrepareExport()
        {
            if (!SaveMaster())
                return false;

            if (!pilots.Any(p => p.Export && !p.IsEmpty))
            {
                MessageBox.Show("出力対象（チェック付き）のパイロットがありません。", "エクスポート",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            return true;
        }

        /// <summary>イベントを選んで、そのイベントのPilots.jsonとFPVTrackside直下のPhotoフォルダへ書き出す</summary>
        private void ExportToEvent_Click(object sender, RoutedEventArgs e)
        {
            if (!PrepareExport())
                return;

            TracksideEvent ev = PickEvent("エクスポート先のイベントを選択");
            if (ev == null)
                return;

            string eventsDir = store.Settings.EventsDir;
            string tracksideRoot = Path.GetFullPath(Path.Combine(eventsDir, ".."));
            string photoDir = Path.Combine(tracksideRoot, "Photo");

            MessageBoxResult confirm = MessageBox.Show(
                $"イベント「{ev.Name}」にエクスポートします。\n\n" +
                $"Pilots.json（上書き・.bakにバックアップ）:\n{ev.PilotsJsonPath}\n\n" +
                $"チャンネル割り当ての書き込み先（上書き・.bakにバックアップ）:\n{Path.Combine(ev.FolderPath, "Event.json")}\n\n" +
                $"写真のコピー先:\n{photoDir}\\\n\n" +
                "※FPVTracksideを終了した状態で実行してください。\nよろしいですか？",
                "エクスポートの確認", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
                return;

            RunExport(ev.PilotsJsonPath, photoDir, $"イベント「{ev.Name}」に書き出しました。",
                Path.Combine(ev.FolderPath, "Event.json"));
        }

        /// <summary>任意のフォルダに Pilots.json + Photo フォルダ一式を書き出す（手動反映用）</summary>
        private void ExportToFolder_Click(object sender, RoutedEventArgs e)
        {
            if (!PrepareExport())
                return;

            var dialog = new OpenFolderDialog
            {
                Title = "Pilots.jsonとPhotoフォルダの出力先を選択",
            };
            if (dialog.ShowDialog(this) != true)
                return;

            RunExport(
                Path.Combine(dialog.FolderName, "Pilots.json"),
                Path.Combine(dialog.FolderName, "Photo"),
                "Pilots.json は events\\<イベントID>\\ に、\n" +
                "Photo フォルダは FPVTrackside.exe と同じフォルダに上書きしてください。");
        }

        private void RunExport(string jsonPath, string photoDir, string note, string eventJsonPath = null)
        {
            try
            {
                // イベントへのエクスポート時は、過去のレース等が参照する旧パイロットを保持する
                int written = store.Export(pilots, jsonPath, photoDir,
                    preserveExistingPilots: eventJsonPath != null, out List<string> warnings);

                // イベントへのエクスポート時はEvent.jsonのチャンネル割り当ても置き換える
                if (eventJsonPath != null && File.Exists(eventJsonPath))
                {
                    var assignments = new List<(Guid PilotId, Guid? ChannelId, string Name)>();
                    foreach (PilotRecord record in pilots.Where(p => p.Export && !p.IsEmpty))
                    {
                        if (!Guid.TryParse(record.ID, out Guid pilotId))
                            continue;

                        Guid? channelId = ChannelMap.TryParse(record.Channel, out ChannelInfo info)
                            ? info.ID
                            : null;
                        assignments.Add((pilotId, channelId, record.Name));
                    }

                    store.UpdateEventChannels(eventJsonPath, assignments, out List<string> channelWarnings);
                    warnings.AddRange(channelWarnings);
                }

                string message = $"{written}名のパイロットを書き出しました。\n\n" +
                    $"出力先:\n{jsonPath}\n{photoDir}\\\n\n" + note;
                if (warnings.Count > 0)
                {
                    message += "\n\n【警告】\n" + string.Join("\n", warnings);
                }

                MessageBox.Show(message, "エクスポート完了", MessageBoxButton.OK,
                    warnings.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("エクスポートに失敗しました:\n" + ex.Message, "エクスポート",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ---------------- イベント選択 ----------------

        /// <summary>
        /// 選択されたフォルダをeventsフォルダに補正する。
        /// イベントフォルダ自体ならその親、FPVTracksideのルートならevents配下を返す。
        /// イベントが1つも見つからなければnull。
        /// </summary>
        private static string NormalizeEventsDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return null;

            // イベントフォルダ自体（Event.jsonがある）を選んだ場合は親のeventsフォルダにする
            if (File.Exists(Path.Combine(dir, "Event.json")))
                dir = Path.GetFullPath(Path.Combine(dir, ".."));

            // FPVTracksideのルート（exeのある場所）を選んだ場合はevents配下にする
            if (!HasAnyEvent(dir))
            {
                string sub = Path.Combine(dir, "events");
                if (Directory.Exists(sub))
                    dir = sub;
            }

            return HasAnyEvent(dir) ? dir : null;
        }

        private static bool HasAnyEvent(string dir)
        {
            try
            {
                return Directory.Exists(dir) &&
                    Directory.EnumerateDirectories(dir).Any(d => File.Exists(Path.Combine(d, "Event.json")));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>eventsフォルダの設定（未設定・不正なら選択を促す）を取得する</summary>
        private string GetEventsDir(bool forcePick = false)
        {
            string normalized = NormalizeEventsDir(store.Settings.EventsDir);
            if (!forcePick && normalized != null)
            {
                if (normalized != store.Settings.EventsDir)
                {
                    store.Settings.EventsDir = normalized;
                    store.SaveSettings();
                }
                return normalized;
            }

            MessageBox.Show(
                "FPVTracksideの events フォルダ（FPVTrackside.exeと同じ場所にある「events」）を選択してください。\n" +
                "FPVTrackside.exeのあるフォルダや個別のイベントフォルダを選んでも自動で補正されます。",
                "eventsフォルダの設定", MessageBoxButton.OK, MessageBoxImage.Information);

            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FPVTrackside", "events");

            while (true)
            {
                var dialog = new OpenFolderDialog
                {
                    Title = "FPVTracksideのeventsフォルダを選択",
                    InitialDirectory = Directory.Exists(store.Settings.EventsDir ?? "")
                        ? store.Settings.EventsDir
                        : (Directory.Exists(defaultDir) ? defaultDir : null),
                };
                if (dialog.ShowDialog(this) != true)
                    return null;

                normalized = NormalizeEventsDir(dialog.FolderName);
                if (normalized == null)
                {
                    MessageBox.Show(
                        $"選択したフォルダにイベントが見つかりません:\n{dialog.FolderName}\n\n" +
                        "FPVTrackside.exeと同じ場所にある「events」フォルダを選択してください。",
                        "eventsフォルダの設定", MessageBoxButton.OK, MessageBoxImage.Warning);
                    continue;
                }

                store.Settings.EventsDir = normalized;
                store.SaveSettings();
                return normalized;
            }
        }

        private void SetEventsDir_Click(object sender, RoutedEventArgs e)
        {
            GetEventsDir(forcePick: true);
        }

        private TracksideEvent PickEvent(string title)
        {
            string eventsDir = GetEventsDir();
            if (eventsDir == null)
                return null;

            List<TracksideEvent> events = store.ListEvents(eventsDir);
            if (events.Count == 0)
            {
                MessageBox.Show($"イベントが見つかりません:\n{eventsDir}", title,
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            var picker = new EventPickerWindow(events, title) { Owner = this };
            return picker.ShowDialog() == true ? picker.SelectedEvent : null;
        }

        // ---------------- インポート ----------------

        /// <summary>イベントを選んで、そのイベントのPilots.jsonをインポートする</summary>
        private void ImportFromEvent_Click(object sender, RoutedEventArgs e)
        {
            TracksideEvent ev = PickEvent("インポートするイベントを選択");
            if (ev == null)
                return;

            if (!File.Exists(ev.PilotsJsonPath))
            {
                MessageBox.Show($"イベント「{ev.Name}」にPilots.jsonがありません。", "インポート",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ImportFile(ev.PilotsJsonPath);
        }

        private void ImportPilotsJson_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "既存のPilots.jsonを選択",
                Filter = "Pilots.json|Pilots.json|JSONファイル|*.json|すべてのファイル|*.*",
            };
            if (dialog.ShowDialog(this) != true)
                return;

            ImportFile(dialog.FileName);
        }

        private void ImportFile(string jsonPath)
        {
            List<PilotRecord> imported;
            List<string> warnings;
            try
            {
                imported = store.ImportPilotsJson(jsonPath, out warnings);
            }
            catch (Exception ex)
            {
                MessageBox.Show("読み込みに失敗しました:\n" + ex.Message, "インポート",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            int added = 0;
            int updated = 0;
            foreach (PilotRecord record in imported)
            {
                PilotRecord existing = pilots.FirstOrDefault(p =>
                    !string.IsNullOrEmpty(p.ID) &&
                    string.Equals(p.ID, record.ID, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    existing.Name = record.Name;
                    existing.Phonetic = record.Phonetic;
                    if (!string.IsNullOrEmpty(record.Channel))
                        existing.Channel = record.Channel;
                    if (!string.IsNullOrEmpty(record.PhotoPath))
                        existing.PhotoPath = record.PhotoPath;
                    existing.FirstName = record.FirstName;
                    existing.LastName = record.LastName;
                    existing.SillyName = record.SillyName;
                    existing.DiscordID = record.DiscordID;
                    existing.VelocidroneUID = record.VelocidroneUID;
                    existing.Aircraft = record.Aircraft;
                    existing.CatchPhrase = record.CatchPhrase;
                    existing.BestResult = record.BestResult;
                    existing.TimingSensitivityPercent = record.TimingSensitivityPercent;
                    existing.PracticePilot = record.PracticePilot;
                    existing.VideoFlipped = record.VideoFlipped;
                    existing.VideoMirrored = record.VideoMirrored;
                    existing.ExternalID = record.ExternalID;
                    updated++;
                }
                else
                {
                    pilots.Add(record);
                    added++;
                }
            }

            string message = $"インポート完了: 追加 {added}名 / 更新 {updated}名";
            if (warnings.Count > 0)
            {
                message += "\n\n【警告】\n" + string.Join("\n", warnings);
            }
            MessageBox.Show(message, "インポート", MessageBoxButton.OK,
                warnings.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }

        // ---------------- その他 ----------------

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = store.DataDir,
                UseShellExecute = true,
            });
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "■ 基本操作\n" +
                "・グリッドに直接入力、またはExcelからコピーしてCtrl+Vで貼り付けできます。\n" +
                "・貼り付けはカレントセルの位置から始まり、足りない行は自動追加されます。\n" +
                "・IDが空の行は保存/エクスポート時にUUIDが自動生成されます。\n\n" +
                "■ 写真\n" +
                "・行を選択して「写真を設定...」でファイルを選ぶと、Photoフォルダにコピーされます。\n" +
                "・グリッドの行に写真や動画をドラッグ&ドロップしても設定できます。\n" +
                "　（複数ファイルはドロップした行から下へ順に設定されます）\n" +
                "・取り込んだファイルは「パイロット名+拡張子」にリネームして保存されます。\n" +
                "・Nameが空の行にはドロップできません。先にNameを入力してください。\n\n" +
                "■ チャンネル（バンド）\n" +
                "・Ch列にE1、F1、R5などのコードを入力（またはドロップダウンから選択）します。\n" +
                "・FPVTracksideに存在しないチャンネルは入力できません。\n" +
                "・イベントへのエクスポート時にEvent.jsonのチャンネル割り当てが置き換わります。\n" +
                "・空欄のパイロットはイベントの既存の割り当てを維持します。\n" +
                "・イベントで選択されていないチャンネルになる場合は、イベント内で最もIDの\n" +
                "  若いチャンネルに変更されます（警告を表示します）。\n\n" +
                "■ エクスポート / インポート\n" +
                "・「出力」にチェックの付いたパイロットだけがPilots.jsonに書き出されます。\n" +
                "・「イベントへエクスポート」はイベント名を選ぶだけで、Pilots.json、チャンネル\n" +
                "  割り当て、Photoフォルダが自動的に正しい場所へ書き込まれます\n" +
                "  （元ファイルは.bakに保存）。\n" +
                "・インポートも同様にイベント名から選べます（チャンネルも取り込みます）。\n" +
                "・初回はFPVTracksideの events フォルダの場所を聞かれます。",
                "使い方", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            dataGrid.CommitEdit(DataGridEditingUnit.Row, true);
            if (!dirty)
                return;

            MessageBoxResult result = MessageBox.Show(
                "変更を保存しますか？", "FPVTrackside Pilot Editor",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
            }
            else if (result == MessageBoxResult.Yes)
            {
                if (!SaveMaster())
                    e.Cancel = true;
            }
        }
    }
}
