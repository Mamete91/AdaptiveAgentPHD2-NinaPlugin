#nullable enable
using AdaptiveAgentForPHD2.NinaPlugin.Health;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace AdaptiveAgentForPHD2.NinaPlugin.Tests
{
    /// <summary>
    /// §131 — un ascoltatore che lancia non deve togliere l'evento agli altri (caso del Minix 05/12:
    /// il pannello lanciava al ritorno online dell'Agente; il Safety Monitor deve saperlo comunque).
    /// </summary>
    [TestClass]
    public sealed class EventiSicuriTests
    {
        [TestMethod]
        public void UnAscoltatoreCheLanciaNonFermaGliAltri()
        {
            var ricevuti = new List<string>();
            var log = new List<string>();
            Action<AgentHealth>? evento = null;
            evento += h => ricevuti.Add("dashboard");
            evento += h => throw new InvalidOperationException("The calling thread cannot access this object");
            evento += h => ricevuti.Add("safety monitor");

            var errori = EventiSicuri.ChiamaTutti(evento, new AgentHealth(true, "3.4.0"), "StatusChanged", log.Add);

            Assert.AreEqual(1, errori);
            CollectionAssert.AreEqual(new[] { "dashboard", "safety monitor" }, ricevuti);
            Assert.AreEqual(1, log.Count);
            StringAssert.Contains(log[0], "StatusChanged");
            StringAssert.Contains(log[0], "cannot access this object");
        }

        [TestMethod]
        public void SenzaAscoltatoriNonSuccedeNiente()
        {
            Assert.AreEqual(0, EventiSicuri.ChiamaTutti<AgentHealth>(null, new AgentHealth(false, null), "StatusChanged", _ => Assert.Fail()));
        }

        [TestMethod]
        public void TuttiBeneNessunLog()
        {
            var n = 0;
            Action<int>? evento = null;
            evento += x => n += x;
            evento += x => n += x;
            Assert.AreEqual(0, EventiSicuri.ChiamaTutti(evento, 2, "StatusUpdated", _ => Assert.Fail()));
            Assert.AreEqual(4, n);
        }
    }
}
