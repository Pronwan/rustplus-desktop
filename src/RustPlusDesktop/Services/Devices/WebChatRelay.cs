using System;
using RustPlusDesk.Models;

namespace RustPlusDesk.Services.Devices
{
    /// <summary>
    /// The rules for the web team chat carried by this app while the cloud cannot reach Facepunch.
    /// See MainWindow.WebChatRelay for the wiring.
    /// </summary>
    public static class WebChatRelay
    {
        /// <summary>How long lines gather before they are sent together.</summary>
        public static readonly TimeSpan FlushDelay = TimeSpan.FromSeconds(1.5);

        /// <summary>Lines per request; the platform takes at most 100.</summary>
        public const int MaxBatch = 100;

        /// <summary>Lines kept while the platform cannot be reached.</summary>
        public const int MaxQueued = 300;

        /// <summary>The platform's name for a chat channel.</summary>
        public static string ChannelName(bool clan) => clan ? "clan" : "team";

        /// <summary>The longest line Rust+ team chat takes; the web refuses longer ones too.</summary>
        public const int MaxSayLength = 128;

        public readonly record struct Line(string SteamId, string? Name, string Message, long Time);

        /// <summary>
        /// A heard line as the platform takes it, or null when it cannot be reported. The server's
        /// own time is what lets the platform tell one line reported by several teammates from
        /// the same words said twice, so a line without one is not reported.
        /// </summary>
        public static Line? ToLine(TeamChatMessage m, DateTime utc)
        {
            if (m.SteamId == 0 || string.IsNullOrWhiteSpace(m.Text)) return null;

            long time = m.ServerTime ?? new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();
            if (time <= 0) return null;

            var name = string.IsNullOrWhiteSpace(m.Author) ? null : Truncate(m.Author, 64);
            return new Line(m.SteamId.ToString(), name, Truncate(m.Text, 512), time);
        }

        /// <summary>Why a web chat line will not be said, or null when it will.</summary>
        public static string? RefuseToSay(DeviceRelayApi.Pending command, ulong mySteamId)
        {
            if (!command.IsSay) return "invalid_request";
            if (mySteamId == 0 || command.RequesterSteamId != mySteamId.ToString()) return "not_yours";
            if (command.Channel is not (null or "team" or "clan")) return "unsupported_channel";
            if (string.IsNullOrWhiteSpace(command.Message) || command.Message!.Length > MaxSayLength) return "invalid_request";
            return null;
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
    }
}
