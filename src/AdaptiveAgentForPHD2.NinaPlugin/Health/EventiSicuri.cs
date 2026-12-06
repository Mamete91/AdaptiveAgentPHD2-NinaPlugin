#nullable enable
using NINA.Core.Utility;
using System;

namespace AdaptiveAgentForPHD2.NinaPlugin.Health
{
    /// <summary>
    /// §131 — chiama gli ascoltatori di un evento UNO PER UNO, ognuno nel suo try/catch.
    ///
    /// Con <c>evento?.Invoke(x)</c> la prima eccezione interrompe la catena: gli ascoltatori iscritti
    /// dopo non vengono chiamati. Sul Minix il 05/12/2026 il pannello della dashboard lanciava a ogni
    /// ritorno online dell'Agente; era iscritto per ultimo e non ha fatto danni, ma bastava che il
    /// Safety Monitor si iscrivesse dopo di lui (riconnessione del monitor con il pannello gia' aperto)
    /// per fargli perdere la notizia "Agente di nuovo raggiungibile". Ora un ascoltatore che sbaglia
    /// viene scritto nel log con il suo nome, e gli altri ricevono l'evento lo stesso.
    /// </summary>
    public static class EventiSicuri
    {
        /// <summary>Restituisce quanti ascoltatori hanno lanciato (0 = tutto bene).</summary>
        public static int ChiamaTutti<T>(Action<T>? evento, T valore, string nomeEvento, Action<string>? log = null)
        {
            if (evento is null) { return 0; }
            var errori = 0;
            foreach (var d in evento.GetInvocationList())
            {
                try
                {
                    ((Action<T>)d).Invoke(valore);
                }
                catch (Exception ex)
                {
                    errori++;
                    var chi = d.Method.DeclaringType?.Name + "." + d.Method.Name;
                    var msg = $"AgentHealthChecker: {nomeEvento} subscriber {chi} threw ({ex.Message}) — the others were notified, safety evaluation continues";
                    if (log is null) { Logger.Warning(msg); } else { log(msg); }
                }
            }
            return errori;
        }
    }
}
