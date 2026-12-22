namespace Apartamentos.Services;

// No se encontro una fila de recibo en el portal del proveedor.
// No equivale necesariamente a que el cliente este al dia.
public sealed class SinRecibosPendientesException : Exception
{
    public SinRecibosPendientesException(string message) : base(message) { }
}
