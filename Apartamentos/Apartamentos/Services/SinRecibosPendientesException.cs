namespace Apartamentos.Services;

// Indica que la consulta finalizo sin encontrar una fila de recibo pendiente.
// No se debe guardar fecha ni monto para ese servicio.
public sealed class SinRecibosPendientesException(string message) : Exception(message);
