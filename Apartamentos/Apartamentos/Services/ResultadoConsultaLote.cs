namespace Apartamentos.Services;

// SinPendientes distingue la ausencia de un recibo de un error real del portal.
public sealed record ResultadoConsultaLote(
    long NumeroServicio,
    ResultadoConsulta? Resultado,
    string? Error,
    bool SinPendientes = false);
