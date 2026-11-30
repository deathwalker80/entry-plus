using System;
using System.Collections.Generic;
using System.Text;

namespace EntryPlus.Core
{
    /// <summary>
    /// SSH page: state and closing of SSH on an EntryNav2 over HSFZ diagnostics, with the requests seen in a bench
    /// capture (19/11/2026): 31 03 A0 FD state, 31 01 A0 FC closing (no security access, the unit restarts).
    /// Opening needs security access with a key Entry Plus does not have: not available for now.
    /// Every request goes through <see cref="Hsfz"/>'s list; every line is shown at once and written to the log.
    /// </summary>
    public static class BenchProbe
    {
        /// <summary>Identification, ports and SSH state, read only.</summary>
        public static void ReadState(IEnumerable<string> hosts, byte target, string huIp, Action<string> emit)
        {
            emit(L.T("Porte aperte su ", "Open ports on ") + huIp + ": " + Hsfz.Ports(huIp));
            using Hsfz h = Hsfz.OpenFirst(hosts, target);
            emit(L.T("Diagnosi via ", "Diagnostics via ") + h.Host + ":" + Hsfz.Port);
            foreach (string q in new[] { "22 F1 90", "22 F1 86", "22 F1 8C", "22 F1 01" })
            {
                emit(Line(h, q));
            }
            byte[] r = h.Request("31 03 A0 FD");
            string text = "31 03 A0 FD: " + Hsfz.Describe(r);
            if (!Hsfz.IsNegative(r, out _) && r.Length >= 5)
            {
                text += r[4] == 0x01
                    ? L.T("  -> stato SSH 01 (valore visto con SSH aperto)", "  -> SSH state 01 (value seen with SSH open)")
                    : L.T("  -> stato SSH ", "  -> SSH state ") + r[4].ToString("X2") + L.T(" (diverso da 01: con SSH aperto si e' visto 01)", " (not 01: 01 was seen with SSH open)");
            }
            emit(text);
        }

        /// <summary>31 01 A0 FC in the default session, as in the capture; the unit restarts by itself.</summary>
        public static void Close(IEnumerable<string> hosts, byte target, Action<string> emit)
        {
            using Hsfz h = Hsfz.OpenFirst(hosts, target);
            emit(L.T("Diagnosi via ", "Diagnostics via ") + h.Host + ":" + Hsfz.Port);
            byte[] r = h.Request("31 01 A0 FC");
            emit("31 01 A0 FC: " + Hsfz.Describe(r));
            emit(Hsfz.IsNegative(r, out _)
                ? L.T("ESITO: chiusura rifiutata (vedi il codice).", "RESULT: closing refused (see the code).")
                : L.T("ESITO: chiusura accettata. La testata si riavvia da sola (circa 2-3 minuti), poi la porta 22 resta chiusa. " +
                        "Entry Plus per ora non puo' riaprirla.",
                    "RESULT: closing accepted. The head unit restarts by itself (about 2-3 minutes), then port 22 stays closed. " +
                        "Entry Plus cannot open it again for now."));
        }

        public static void Reset(IEnumerable<string> hosts, byte target, Action<string> emit)
        {
            using Hsfz h = Hsfz.OpenFirst(hosts, target);
            emit(L.T("Diagnosi via ", "Diagnostics via ") + h.Host + ":" + Hsfz.Port);
            emit(Line(h, "11 01"));
        }

        /// <summary>One request and its answer. A timeout stops the whole sequence (a late answer must not be taken for the next one).</summary>
        private static string Line(Hsfz h, string q)
        {
            byte[] r = h.Request(q);
            string text = Hsfz.Describe(r);
            if (q == "22 F1 90" && !Hsfz.IsNegative(r, out _) && r.Length > 3)
            {
                text += "  \"" + Encoding.Latin1.GetString(r, 3, r.Length - 3).Trim('\0', ' ') + "\"";
            }
            return q + ": " + text;
        }
    }
}
