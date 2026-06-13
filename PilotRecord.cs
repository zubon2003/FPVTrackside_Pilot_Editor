using System.ComponentModel;

namespace PilotEditor
{
    /// <summary>
    /// エディタ内部で管理するパイロット1名分のデータ。
    /// Name / Phonetic / PhotoPath / ID をグリッドで編集し、
    /// それ以外のフィールドは既存Pilots.jsonからの取り込み値を保持して書き戻す。
    /// </summary>
    public class PilotRecord : INotifyPropertyChanged
    {
        private bool export = true;
        private string name = "";
        private string phonetic = "";
        private string channel = "";
        private string photoPath = "";
        private string id = "";

        /// <summary>チェックされた行だけがPilots.jsonに書き出される</summary>
        public bool Export
        {
            get => export;
            set { if (export != value) { export = value; OnChanged(nameof(Export)); } }
        }

        public string Name
        {
            get => name;
            set { value ??= ""; if (name != value) { name = value; OnChanged(nameof(Name)); } }
        }

        public string Phonetic
        {
            get => phonetic;
            set { value ??= ""; if (phonetic != value) { phonetic = value; OnChanged(nameof(Phonetic)); } }
        }

        /// <summary>
        /// チャンネルコード（例: E1, F1, R5）。イベントへのエクスポート時にPilotChannelsへ反映される。
        /// RaceLib\Channel.cs に存在しないチャンネルは受け付けない（値を変更しない）。
        /// </summary>
        public string Channel
        {
            get => channel;
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    value = "";
                else if (ChannelMap.TryParse(value, out ChannelInfo info))
                    value = info.Code;
                else
                    return;

                if (channel != value) { channel = value; OnChanged(nameof(Channel)); }
            }
        }

        /// <summary>Photoフォルダ内のファイル名のみ（パスを含まない）</summary>
        public string PhotoPath
        {
            get => photoPath;
            set { value ??= ""; if (photoPath != value) { photoPath = value; OnChanged(nameof(PhotoPath)); } }
        }

        /// <summary>GUID文字列。空の場合は保存/エクスポート時に自動生成される</summary>
        public string ID
        {
            get => id;
            set { value ??= ""; if (id != value) { id = value; OnChanged(nameof(ID)); } }
        }

        // ---- 以下はグリッドでは編集しないが、インポート時の値を保持して書き戻す ----
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string SillyName { get; set; }
        public string DiscordID { get; set; }
        public string VelocidroneUID { get; set; }
        public string Aircraft { get; set; }
        public string CatchPhrase { get; set; }
        public string BestResult { get; set; }
        public int TimingSensitivityPercent { get; set; } = 100;
        public bool PracticePilot { get; set; }
        public bool VideoFlipped { get; set; }
        public bool VideoMirrored { get; set; }
        public int ExternalID { get; set; }

        public bool IsEmpty =>
            string.IsNullOrWhiteSpace(Name) &&
            string.IsNullOrWhiteSpace(Phonetic) &&
            string.IsNullOrWhiteSpace(PhotoPath);

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
