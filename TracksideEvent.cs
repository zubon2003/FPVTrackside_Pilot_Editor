using System;
using System.IO;

namespace PilotEditor
{
    /// <summary>FPVTracksideのevents\&lt;EventId&gt;フォルダ1つ分の情報</summary>
    public class TracksideEvent
    {
        public string Name { get; set; }
        public string FolderPath { get; set; }
        public DateTime LastOpened { get; set; }

        public string FolderName => Path.GetFileName(FolderPath);
        public string PilotsJsonPath => Path.Combine(FolderPath, "Pilots.json");
        public string LastOpenedText =>
            LastOpened == default ? "" : LastOpened.ToString("yyyy/MM/dd HH:mm");
    }

    /// <summary>settings.jsonに永続化するアプリ設定</summary>
    public class AppSettings
    {
        /// <summary>FPVTracksideのeventsフォルダのパス</summary>
        public string EventsDir { get; set; }
    }
}
