#nullable enable
using AdaptiveAgentForPHD2.NinaPlugin.Health;
using AdaptiveAgentForPHD2.NinaPlugin.Safety;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace AdaptiveAgentForPHD2.NinaPlugin.Tests
{
    /// <summary>
    /// §132 — GUIDA NON DISPONIBILE. La sequenza puo' usare la guida solo se la catena e'
    /// intera: NINA collegato a PHD2, PHD2 raggiungibile, camera e montatura collegate in PHD2.
    /// Casi reali o verificati sul codice: USB della camera staccata (PHD2 annuncia uno stop
    /// qualunque, il monitor restava SAFE), PHD2 crashato il 05/12 alle 20:13:06 (NINA
    /// scollegato fino alle 21:01), PHD2 scollegato a mano da NINA.
    /// Impostazioni del Minix: intervallo 15 s, conferma 60 s = 4 controlli.
    /// </summary>
    [TestClass]
    public sealed class GuideChainTests
    {
        private sealed class MinixSettings : ISafetySettings
        {
            public int HealthCheckIntervalSeconds { get; set; } = 15;
            public int StarLostConsolidationSeconds { get; set; } = 180;
            public bool CloudSafetyEnabled { get; set; } = true;
            public int ClearSafePolls { get; set; } = 2;
            public bool AgentLostUnsafeEnabled { get; set; } = true;
            public int AgentLostUnsafePolls { get; set; } = 4;
            public bool GuideUnobservableEnabled { get; set; } = true;
            public int GuideSilenceSeconds { get; set; } = 90;
            public int GuideUnobservablePolls { get; set; } = 3;
            public int SkyDegradingUnsafePolls { get; set; } = 8;
            public bool GuideUnavailableEnabled { get; set; } = true;
            public int GuideUnavailableSeconds { get; set; } = 60;
        }

        private const int Conferma = 4;   // 60 s / 15 s

        private static AgentStatusSnapshot Snap(
            bool expected = true, bool tracked = true, bool? lost = false,
            bool? nina = true, bool? link = true, bool? eq = true,
            bool skyOk = true, double frameAge = 1)
            => new("NORMAL", true, "CLEAR", true, 0.97, null, true,
                   GuideFrameAgeS: frameAge, GuidingExpected: expected,
                   StarLost: lost, StarLostS: 0, StarTracked: tracked,
                   SkyOk: skyOk, ChannelReady: true, GuideJudgeReady: true,
                   Phd2Link: link, Phd2EquipmentConnected: eq, NinaGuiderConnected: nina);

        /// <summary>Guida sana: arma il latch (la guida e' stata usata).</summary>
        private static AgentStatusSnapshot Guida() => Snap();

        /// <summary>USB staccata: PHD2 vivo, guida fermata e annunciata, attrezzatura scollegata.</summary>
        private static AgentStatusSnapshot UsbStaccata() => Snap(expected: false, tracked: false, eq: false);

        /// <summary>PHD2 crashato: NINA scollegato, l'Agente non lo raggiunge, attrezzatura ignota.</summary>
        private static AgentStatusSnapshot Phd2Caduto() => Snap(tracked: false, nina: false, link: false, eq: null);

        private static SafetyDecision Run(SafetyDecisionEngine e, ISafetySettings s, AgentStatusSnapshot snap, int n)
        {
            var last = SafetyDecision.NoChange;
            for (int i = 0; i < n; i++)
            {
                var d = e.Evaluate(snap, s);
                if (d != SafetyDecision.NoChange) { last = d; }
            }
            return last;
        }

        private static (SafetyDecisionEngine, MinixSettings) InGuida()
        {
            var e = new SafetyDecisionEngine();
            var s = new MinixSettings();
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, Guida(), 5));
            return (e, s);
        }

        // ================================================================ ingresso
        [TestMethod]
        public void UsbStaccata_DopoUnMinuto_Unsafe()
        {
            // Prima del §132 il monitor restava SAFE tutta la notte e NINA scattava senza guida.
            var (e, s) = InGuida();
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, UsbStaccata(), Conferma - 1),
                "la riconnessione che PHD2 tenta da solo deve avere il suo tempo");
            Assert.AreEqual(SafetyDecision.BecameUnsafe, e.Evaluate(UsbStaccata(), s));
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.LastCause);
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.CurrentCause);
            StringAssert.Contains(e.LastTickSummary, "unavail=1");
        }

        [TestMethod]
        public void Phd2Crashato_NinaScollegato_Unsafe()
        {
            var (e, s) = InGuida();
            Assert.AreEqual(SafetyDecision.BecameUnsafe, Run(e, s, Phd2Caduto(), Conferma));
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.LastCause);
        }

        [TestMethod]
        public void Phd2ScollegatoAMano_DaNina_MentrePhd2GuidaDaSolo_Unsafe()
        {
            // Decisione dell'operatore (06/12): NINA non puo' fare dither ne' fermare la guida
            // al flip, quindi la sequenza aspetta finche' la guida torna sua.
            var (e, s) = InGuida();
            Assert.AreEqual(SafetyDecision.BecameUnsafe, Run(e, s, Snap(nina: false), Conferma));
        }

        [TestMethod]
        public void PrimaDiAverGuidato_UnaCatenaIncompleta_NonConta()
        {
            // Sera, prima di guidare (o i flat): PHD2 non ancora collegato non e' un rischio.
            var e = new SafetyDecisionEngine();
            var s = new MinixSettings();
            var d = Run(e, s, Snap(expected: false, tracked: false, nina: false, link: false, eq: null), 60);
            Assert.AreEqual(SafetyDecision.NoChange, d);
        }

        [TestMethod]
        public void StopVolontarioDellaGuida_CatenaIntera_NessunAllarme()
        {
            var (e, s) = InGuida();
            var d = Run(e, s, Snap(expected: false, tracked: false), 60);
            Assert.AreEqual(SafetyDecision.NoChange, d);
        }

        [TestMethod]
        public void RisposteIgnote_NonRomponoLaCatena()
        {
            // Agente vecchio (niente campi) o plugin senza il servizio della guida.
            var (e, s) = InGuida();
            var d = Run(e, s, Snap(expected: false, tracked: false, nina: null, link: null, eq: null), 60);
            Assert.AreEqual(SafetyDecision.NoChange, d);
        }

        [TestMethod]
        public void UnControlloBuonoInMezzo_NonAzzeraIlConto()
        {
            // Accumulatore leaky (lezione §55): 3 rotti, 1 buono, poi 2 rotti → unsafe.
            var (e, s) = InGuida();
            Run(e, s, UsbStaccata(), 3);
            Run(e, s, Snap(expected: false, tracked: false), 1);
            Assert.AreEqual(SafetyDecision.BecameUnsafe, Run(e, s, UsbStaccata(), 2));
        }

        [TestMethod]
        public void Spento_NonScattaMai()
        {
            var (e, s) = InGuida();
            s.GuideUnavailableEnabled = false;
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, UsbStaccata(), 60));
        }

        [TestMethod]
        public void IlResetDelMonitor_Disarma()
        {
            var (e, s) = InGuida();
            e.Reset();
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, UsbStaccata(), 60));
        }

        // ================================================================ uscita
        [TestMethod]
        public void CatenaRicucita_MaGuidaNonAncoraRipartita_ResteUnsafe()
        {
            var (e, s) = InGuida();
            Run(e, s, UsbStaccata(), Conferma);
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, Snap(expected: true, tracked: false), 10));
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.CurrentCause);
        }

        [TestMethod]
        public void GuidaRipartita_PassaAlCielo_PoiSafeColSereno()
        {
            var (e, s) = InGuida();
            Run(e, s, UsbStaccata(), Conferma);
            // Primo controllo con la guida di nuovo tracciata: il latch passa al cielo della
            // guida (saturato) — non ancora SAFE.
            Assert.AreEqual(SafetyDecision.NoChange, e.Evaluate(Guida(), s));
            Assert.AreEqual(SafetyCause.Cloud, e.CurrentCause);
            Assert.AreEqual(SafetyDecision.BecameSafe, Run(e, s, Guida(), 2));
        }

        [TestMethod]
        public void GuidaRipartita_ConNinaAncoraScollegato_ResteUnsafe()
        {
            // PHD2 riavviato e guida ripartita a mano in PHD2: l'Agente la vede, NINA no.
            var (e, s) = InGuida();
            Run(e, s, Phd2Caduto(), Conferma);
            Assert.AreEqual(SafetyDecision.NoChange, Run(e, s, Snap(nina: false), 20));
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.CurrentCause);
        }

        [TestMethod]
        public void LaCausaAMonteVinceSulleAltre()
        {
            // Col PHD2 caduto anche il canale tace: la causa da mostrare e' la guida scollegata.
            var (e, s) = InGuida();
            Run(e, s, Snap(tracked: false, nina: false, link: false, eq: null, frameAge: 400), 10);
            Assert.AreEqual(SafetyCause.GuideUnavailable, e.CurrentCause);
        }

        // ================================================================ GuideChain
        [TestMethod]
        public void IsBroken_SoloSuUnNoEsplicito()
        {
            Assert.IsFalse(GuideChain.IsBroken(true, true, true));
            Assert.IsFalse(GuideChain.IsBroken(null, null, null));
            Assert.IsTrue(GuideChain.IsBroken(false, null, null));
            Assert.IsTrue(GuideChain.IsBroken(true, false, null));
            Assert.IsTrue(GuideChain.IsBroken(true, true, false));
        }

        [TestMethod]
        public void PollsFor_ArrotondaInSuEMaiSottoUno()
        {
            Assert.AreEqual(4, GuideChain.PollsFor(60, 15));
            Assert.AreEqual(5, GuideChain.PollsFor(61, 15));
            Assert.AreEqual(1, GuideChain.PollsFor(15, 60));
            Assert.AreEqual(1, GuideChain.PollsFor(0, 0));
        }

        [TestMethod]
        public void Describe_NominaGliAnelliRotti()
        {
            StringAssert.Contains(GuideChain.Describe(false, true, true), "not connected to PHD2");
            StringAssert.Contains(GuideChain.Describe(true, true, false), "guide camera or mount");
            Assert.AreEqual("guide chain whole", GuideChain.Describe(true, null, true));
        }

        // ================================================================ la sonda
        [TestMethod]
        public void Sonda_NinaScollegato_Collega()
        {
            Assert.AreEqual(GuideRepair.Connect,
                GuideRepairPolicy.Decide(false, null, TimeSpan.FromHours(1)));
        }

        [TestMethod]
        public void Sonda_AttrezzaturaPersa_ScollegaERicollega()
        {
            Assert.AreEqual(GuideRepair.Reconnect,
                GuideRepairPolicy.Decide(true, false, TimeSpan.FromHours(1)));
        }

        [TestMethod]
        public void Sonda_CatenaInteraOIgnota_NonTocca()
        {
            Assert.AreEqual(GuideRepair.None, GuideRepairPolicy.Decide(true, true, TimeSpan.FromHours(1)));
            Assert.AreEqual(GuideRepair.None, GuideRepairPolicy.Decide(true, null, TimeSpan.FromHours(1)));
        }

        [TestMethod]
        public void Sonda_AlMassimoUnTentativoOgniDieciMinuti()
        {
            Assert.AreEqual(GuideRepair.None,
                GuideRepairPolicy.Decide(false, false, TimeSpan.FromMinutes(9.9)));
            Assert.AreEqual(GuideRepair.Connect,
                GuideRepairPolicy.Decide(false, false, TimeSpan.FromMinutes(10)));
        }
    }
}
