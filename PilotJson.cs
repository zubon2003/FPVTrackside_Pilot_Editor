using System;

namespace PilotEditor
{
    /// <summary>
    /// FPVTracksideのevents\&lt;EventId&gt;\Pilots.jsonと同じ構造・プロパティ順のDTO。
    /// （FPVTracksideCore DB\Pilot.cs + DatabaseObject の ID / ExternalID に対応）
    /// </summary>
    public class PilotJson
    {
        public string Name { get; set; }
        public string Phonetic { get; set; }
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
        public string PhotoPath { get; set; }
        public bool VideoFlipped { get; set; }
        public bool VideoMirrored { get; set; }
        public Guid ID { get; set; }
        public int ExternalID { get; set; }
    }
}
