using System.IO.Ports;

namespace Carnisys.Balanza.Agent
{
    public interface IBalanzaDriver
    {
        string Marca { get; }
        string Modelo { get; }
        // true: la marca contesta rapido y el lector la consulta cada ~110 ms (ver BalanzaReaderService, 2026-12-12).
        bool LecturaRapida { get; }
        void PrepararPuerto(SerialPort port, BalanzaConfig config);
        void SolicitarPeso(SerialPort port);
        LecturaPeso ParsearRespuesta(string raw, BalanzaConfig config);
    }
}
