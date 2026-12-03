using System.Security.Cryptography;

namespace Gineco;

internal static class RespaldoCifrado
{
    private static ReadOnlySpan<byte> Formato => "GINECO01"u8;
    private const int Sal = 16;
    private const int Nonce = 12;
    private const int Etiqueta = 16;
    private const int Iteraciones = 600_000;
    private const int Encabezado = 8 + Sal + Nonce;
    internal const int MinimoClave = 12;
    internal const int MaximoBytes = 256 * 1024 * 1024;

    internal static byte[] Cifrar(byte[] contenido, string clave)
    {
        ValidarClave(clave);
        if (contenido.Length is 0 or > MaximoBytes) throw new InvalidDataException("La base supera el tamaño admitido para respaldos.");
        byte[] respaldo = new byte[Encabezado + Etiqueta + contenido.Length];
        Formato.CopyTo(respaldo);
        RandomNumberGenerator.Fill(respaldo.AsSpan(Formato.Length, Sal + Nonce));
        byte[] derivada = Derivar(clave, respaldo);
        try
        {
            using var aes = new AesGcm(derivada, Etiqueta);
            aes.Encrypt(respaldo.AsSpan(Formato.Length + Sal, Nonce), contenido, respaldo.AsSpan(Encabezado + Etiqueta),
                respaldo.AsSpan(Encabezado, Etiqueta), respaldo.AsSpan(0, Encabezado));
            return respaldo;
        }
        finally { CryptographicOperations.ZeroMemory(derivada); }
    }

    internal static byte[] Descifrar(byte[] respaldo, string clave)
    {
        ValidarClave(clave);
        int longitud = respaldo.Length - Encabezado - Etiqueta;
        if (longitud is <= 0 or > MaximoBytes || !respaldo.AsSpan(0, Formato.Length).SequenceEqual(Formato))
            throw new InvalidDataException("Selecciona un respaldo válido de Gineco.");
        byte[] contenido = new byte[longitud];
        byte[] derivada = Derivar(clave, respaldo);
        try
        {
            using var aes = new AesGcm(derivada, Etiqueta);
            aes.Decrypt(respaldo.AsSpan(Formato.Length + Sal, Nonce), respaldo.AsSpan(Encabezado + Etiqueta),
                respaldo.AsSpan(Encabezado, Etiqueta), contenido, respaldo.AsSpan(0, Encabezado));
            return contenido;
        }
        catch (CryptographicException error)
        {
            CryptographicOperations.ZeroMemory(contenido);
            throw new InvalidDataException("Comprueba la contraseña del respaldo y la integridad del archivo.", error);
        }
        finally { CryptographicOperations.ZeroMemory(derivada); }
    }

    private static void ValidarClave(string clave)
    {
        if (clave.Length < MinimoClave || string.IsNullOrWhiteSpace(clave))
            throw new ArgumentException($"La contraseña del respaldo debe tener al menos {MinimoClave} caracteres.");
    }

    private static byte[] Derivar(string clave, byte[] respaldo) =>
        Rfc2898DeriveBytes.Pbkdf2(clave, respaldo.AsSpan(Formato.Length, Sal), Iteraciones, HashAlgorithmName.SHA256, 32);
}
