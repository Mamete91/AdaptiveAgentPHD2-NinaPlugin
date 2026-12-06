#nullable enable
using System;
using System.Collections.Generic;

namespace AdaptiveAgentForPHD2.NinaPlugin.Safety
{
    /// <summary>
    /// §132 — la CATENA della guida: la sequenza puo' usare la guida solo se sono interi
    /// tutti gli anelli fra NINA e il cielo.
    ///
    ///   NINA ── PHD2 ── camera di guida / montatura
    ///     │       │
    ///     │       └─ Agente (un suo collegamento separato con PHD2)
    ///     └─ plugin
    ///
    /// Tre domande, ognuna a chi sa la risposta (nessuna deduzione):
    ///   • NINA e' collegato a PHD2?            → NINA stesso (IGuiderMediator.GetInfo().Connected).
    ///     Verificato sul sorgente NINA 3.2: quando PHD2 cade, PHD2Guider.RunListener mette
    ///     Connected=false e GuiderVM si scollega; NON si ricollega da solo (05/12/2026: crash
    ///     alle 20:13:06, NINA di nuovo collegato solo alle 21:01, a mano).
    ///   • l'Agente parla con PHD2?             → l'Agente (`controller.phd2_link`).
    ///   • PHD2 ha camera e montatura?          → PHD2 via l'Agente (`controller.phd2_attrezzatura`,
    ///     `get_connected`): staccata la USB, PHD2 ferma la guida e lo annuncia come uno stop
    ///     qualunque — solo questa domanda distingue il guasto dallo stop voluto.
    ///
    /// Una risposta IGNOTA (null: Agente vecchio, PHD2 caduto per l'attrezzatura) non rompe
    /// la catena: si decide solo su un "no" esplicito.
    /// </summary>
    public static class GuideChain
    {
        /// <summary>Almeno un anello risponde esplicitamente "no".</summary>
        public static bool IsBroken(bool? ninaGuiderConnected, bool? phd2Link, bool? phd2Equipment)
            => ninaGuiderConnected == false || phd2Link == false || phd2Equipment == false;

        /// <summary>Quanti controlli di fila corrispondono ai secondi di conferma (almeno 1).</summary>
        public static int PollsFor(int seconds, int intervalSeconds)
            => Math.Max(1, (int)Math.Ceiling(Math.Max(1, seconds) / (double)Math.Max(1, intervalSeconds)));

        /// <summary>Quali anelli sono rotti, in inglese per il log di NINA.</summary>
        public static string Describe(bool? ninaGuiderConnected, bool? phd2Link, bool? phd2Equipment)
        {
            var rotti = new List<string>();
            if (ninaGuiderConnected == false) { rotti.Add("N.I.N.A. is not connected to PHD2"); }
            if (phd2Link == false) { rotti.Add("the Agent cannot reach PHD2 (closed or crashed?)"); }
            if (phd2Equipment == false) { rotti.Add("PHD2 has lost its guide camera or mount"); }
            return rotti.Count == 0 ? "guide chain whole" : string.Join("; ", rotti);
        }
    }

    /// <summary>§132 — cosa puo' fare la sonda per ricucire la catena.</summary>
    public enum GuideRepair
    {
        /// <summary>Niente da fare (catena intera, o tentativo troppo recente).</summary>
        None,
        /// <summary>NINA non e' collegato a PHD2: collegare la guida in NINA. NINA avvia PHD2 se
        /// e' sullo stesso PC e gli chiede di collegare camera e montatura (EnsurePHD2EquipmentConnected).</summary>
        Connect,
        /// <summary>NINA e' collegato ma PHD2 ha perso l'attrezzatura: scollegare e ricollegare la
        /// guida in NINA, perche' e' al collegamento che NINA chiede a PHD2 di ricollegare
        /// camera e montatura (avviare la guida non lo fa).</summary>
        Reconnect,
    }

    /// <summary>§132 — la decisione della sonda, separata per i test.</summary>
    public static class GuideRepairPolicy
    {
        /// <summary>Al massimo un tentativo ogni 10 minuti: il 05/12 il driver ZWO faceva cadere
        /// PHD2 a ogni "Connecting to camera" — ritentare a raffica lo farebbe crollare in
        /// continuazione.</summary>
        public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(10);

        public static GuideRepair Decide(bool ninaGuiderConnected, bool? phd2Equipment, TimeSpan sinceLastRepair)
        {
            if (sinceLastRepair < MinInterval) { return GuideRepair.None; }
            if (!ninaGuiderConnected) { return GuideRepair.Connect; }
            if (phd2Equipment == false) { return GuideRepair.Reconnect; }
            return GuideRepair.None;
        }
    }
}
