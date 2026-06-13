using System;
using System.Collections.Generic;
using System.Linq;

namespace PilotEditor
{
    /// <summary>FPVTracksideの1チャンネル分の定義（RaceLib\Channel.cs と同じID体系）</summary>
    public class ChannelInfo
    {
        /// <summary>エディタで入力するコード（例: F1, R1, E1, ZR1, DR1）</summary>
        public string Code { get; set; }
        /// <summary>FPVTrackside上の表示名（GetBandChannelTextと同形式）</summary>
        public string TracksideName { get; set; }
        public string BandName { get; set; }
        public int Number { get; set; }
        /// <summary>RaceLib\Channel.cs の整数ID（GUIDの先頭4バイト）</summary>
        public int IdNumber { get; set; }
        public Guid ID { get; set; }

        public override string ToString() => Code;
    }

    /// <summary>
    /// FPVTracksideの全チャンネル定義。
    /// ChannelのGUIDは整数IDをリトルエンディアンで先頭4バイトに埋め込んだもの
    /// （例: E1 = ID 41 = 00000029-0000-0000-0000-000000000000）。
    /// </summary>
    public static class ChannelMap
    {
        public static readonly List<ChannelInfo> All = new List<ChannelInfo>();
        public static string[] AllCodes { get; }

        private static readonly Dictionary<string, ChannelInfo> byCode =
            new Dictionary<string, ChannelInfo>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<Guid, ChannelInfo> byGuid =
            new Dictionary<Guid, ChannelInfo>();

        static ChannelMap()
        {
            // RaceLib\Channel.cs の静的チャンネル定義と同じ整数ID
            AddBand("Fatshark", 1, 8, "F{0}", "F{0}", "{0}");
            AddBand("Raceband", 9, 8, "R{0}", "R{0}", "{0}");
            AddBand("A", 17, 8, "A{0}", "A{0}", "{0}");
            AddBand("B", 25, 8, "B{0}", "B{0}", "{0}");
            AddBand("DJIFPVHD", 33, 8, "D{0}", "D{0}", "{0}");
            AddBand("E", 41, 8, "E{0}", "E{0}", "{0}");
            AddBand("HDZero", 49, 8, "ZR{0}", "ZR{0}", "R{0}");
            Add("HDZero", 57, 2, "ZF2", "ZF2", "F2");
            Add("HDZero", 58, 4, "ZF4", "ZF4", "F4");
            AddBand("LowBand", 59, 8, "L{0}", "L{0}", "{0}");
            AddBand("Diatone", 67, 8, "T{0}", "D{0}", "{0}");
            AddBand("DJIO3", 75, 7, "O{0}", "D{0}", "{0}");
            AddBand("DJIO4", 100, 8, "DR{0}", "DR{0}", "R{0}");
            AddBand("WalkSnail", 110, 8, "WR{0}", "WR{0}", "R{0}");

            AllCodes = All.Select(c => c.Code).ToArray();
        }

        private static void AddBand(string bandName, int startId, int count,
            string codeFormat, string tracksideFormat, string aliasSuffixFormat)
        {
            for (int n = 1; n <= count; n++)
            {
                Add(bandName, startId + (n - 1), n,
                    string.Format(codeFormat, n),
                    string.Format(tracksideFormat, n),
                    string.Format(aliasSuffixFormat, n));
            }
        }

        private static void Add(string bandName, int id, int number, string code, string tracksideName, string aliasSuffix)
        {
            var info = new ChannelInfo
            {
                Code = code,
                TracksideName = tracksideName,
                BandName = bandName,
                Number = number,
                IdNumber = id,
                ID = ToGuid(id),
            };
            All.Add(info);
            byCode[code] = info;
            byGuid[info.ID] = info;
            // バンド名フル表記も受け付ける（例: "Raceband 1", "HDZero R1", "DJIO4 R3"）
            byCode[CompactKey(bandName + aliasSuffix)] = info;
        }

        private static Guid ToGuid(int id)
        {
            byte[] bytes = new byte[16];
            BitConverter.GetBytes(id).CopyTo(bytes, 0);
            return new Guid(bytes);
        }

        private static string CompactKey(string text) =>
            text.Replace(" ", "").Replace("-", "").Replace("_", "");

        public static bool TryParse(string text, out ChannelInfo info)
        {
            info = null;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            return byCode.TryGetValue(CompactKey(text.Trim()), out info);
        }

        public static ChannelInfo FromGuid(Guid id)
        {
            byGuid.TryGetValue(id, out ChannelInfo info);
            return info;
        }
    }
}
