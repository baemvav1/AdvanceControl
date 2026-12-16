using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Advance_Control.Services.CorreoUsuario;
using Advance_Control.Services.Logging;
using Advance_Control.Services.Notificacion;

namespace Advance_Control.Services.Email;

/// <summary>
/// Implementación del servicio de correo usando Hostinger:
/// - SMTP: smtp.hostinger.com:587 (STARTTLS)
/// - IMAP: imap.hostinger.com:993 (SSL)
/// Las credenciales se leen desde la configuración de correo del usuario en la API.
/// </summary>
public class EmailService : IEmailService
{
    private const string SmtpHost = "smtp.hostinger.com";
    private const int SmtpPort = 587;

    private const string ImapHost = "imap.hostinger.com";
    private const int ImapPort = 993;

    private readonly ICorreoUsuarioService _correoUsuarioService;
    private readonly ILoggingService _logger;
    private readonly INotificacionService _notificacionService;

    public EmailService(ICorreoUsuarioService correoUsuarioService, ILoggingService logger, INotificacionService notificacionService)
    {
        _correoUsuarioService = correoUsuarioService ?? throw new ArgumentNullException(nameof(correoUsuarioService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _notificacionService = notificacionService ?? throw new ArgumentNullException(nameof(notificacionService));
    }

    // -------------------------------------------------------------------------
    // Conexiones: validación del certificado del servidor
    // -------------------------------------------------------------------------

    private static SmtpClient NuevoSmtp() => new() { ServerCertificateValidationCallback = ValidarCertificado };

    private static ImapClient NuevoImap() => new() { ServerCertificateValidationCallback = ValidarCertificado };

    /// <summary>
    /// Acepta el certificado si es válido. También lo acepta cuando el ÚNICO problema es que
    /// no se pudo consultar la revocación porque el servidor de revocación no respondió
    /// (el 2026-12-15 eso canceló el envío de datos de acceso del portal). Cualquier otro
    /// problema —nombre distinto, certificado vencido, cadena no confiable o revocado— se rechaza.
    /// </summary>
    private static bool ValidarCertificado(object sender, X509Certificate? certificado, X509Chain? cadena, SslPolicyErrors errores)
    {
        if (errores == SslPolicyErrors.None)
            return true;

        if (errores != SslPolicyErrors.RemoteCertificateChainErrors || cadena == null)
            return false;

        return cadena.ChainStatus.All(estado =>
            estado.Status is X509ChainStatusFlags.NoError
                or X509ChainStatusFlags.RevocationStatusUnknown
                or X509ChainStatusFlags.OfflineRevocation);
    }

    // -------------------------------------------------------------------------
    // Credenciales
    // -------------------------------------------------------------------------

    private async Task<(string usuario, string password)> ObtenerCredencialesAsync()
    {
        var configuracion = await _correoUsuarioService.GetCorreoActualAsync();

        if (configuracion == null
            || string.IsNullOrWhiteSpace(configuracion.Email)
            || string.IsNullOrWhiteSpace(configuracion.Password))
        {
            throw new InvalidOperationException("No hay credenciales de correo configuradas para el usuario actual.");
        }

        return (configuracion.Email, configuracion.Password);
    }

    // -------------------------------------------------------------------------
    // Verificar conexión SMTP
    // -------------------------------------------------------------------------

    public async Task<string> VerifyConnectionAsync()
    {
        try
        {
            var (usuario, password) = await ObtenerCredencialesAsync();
            return await VerifyConnectionAsync(usuario, password);
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return "Error de autenticación: usuario o contraseña incorrectos.";
        }
        catch (Exception ex)
        {
            return $"No se pudo conectar al servidor: {ex.Message}";
        }
    }

    public async Task<string> VerifyConnectionAsync(string email, string password)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                return "El correo y la contraseña son obligatorios.";

            using var client = NuevoSmtp();
            await client.ConnectAsync(SmtpHost, SmtpPort, SecureSocketOptions.StartTls);
            await client.AuthenticateAsync(email, password);
            await client.DisconnectAsync(true);

            return "Conexión exitosa. Las credenciales son válidas.";
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return "Error de autenticación: usuario o contraseña incorrectos.";
        }
        catch (Exception ex)
        {
            return $"No se pudo conectar al servidor: {ex.Message}";
        }
    }

    // -------------------------------------------------------------------------
    // Enviar correo
    // -------------------------------------------------------------------------

    /// <summary>
    /// Convierte un correo a dirección MIME; si está mal capturado (p. ej. "x@dominio,com")
    /// avisa cuál es, en vez del "Unexpected token at offset N" de MimeKit.
    /// </summary>
    private static MailboxAddress Direccion(string correo, string rol)
    {
        var texto = correo?.Trim() ?? string.Empty;
        if (MailboxAddress.TryParse(texto, out var direccion) && direccion.Address.Contains('@'))
            return direccion;
        throw new ArgumentException($"El correo del {rol} \"{correo}\" no es válido. Corrígelo (por ejemplo en el contacto) y vuelve a enviar.");
    }

    public async Task SendEmailAsync(EmailMessage mensaje)
    {
        if (mensaje is null) throw new ArgumentNullException(nameof(mensaje));
        if (mensaje.Para.Count == 0) throw new ArgumentException("El correo debe tener al menos un destinatario.", nameof(mensaje));
        if (string.IsNullOrWhiteSpace(mensaje.Asunto)) throw new ArgumentException("El asunto no puede estar vacío.", nameof(mensaje));
        if (string.IsNullOrWhiteSpace(mensaje.CuerpoTexto) && string.IsNullOrWhiteSpace(mensaje.CuerpoHtml))
            throw new ArgumentException("El correo debe tener cuerpo de texto o HTML.", nameof(mensaje));

        var (usuario, password) = await ObtenerCredencialesAsync();

        var mime = new MimeMessage();
        mime.From.Add(Direccion(usuario, "remitente"));

        foreach (var para in mensaje.Para)
            mime.To.Add(Direccion(para, "destinatario"));

        foreach (var cc in mensaje.CC)
            mime.Cc.Add(Direccion(cc, "copia (CC)"));

        foreach (var cco in mensaje.CCO)
            mime.Bcc.Add(Direccion(cco, "copia oculta (CCO)"));

        mime.Subject = mensaje.Asunto;

        // Construir cuerpo
        var builder = new BodyBuilder();
        if (!string.IsNullOrWhiteSpace(mensaje.CuerpoHtml))
            builder.HtmlBody = mensaje.CuerpoHtml;
        if (!string.IsNullOrWhiteSpace(mensaje.CuerpoTexto))
            builder.TextBody = mensaje.CuerpoTexto;

        // Adjuntos
        foreach (var (nombreArchivo, contenido) in mensaje.Adjuntos)
            builder.Attachments.Add(nombreArchivo, contenido);

        // Firma inline via CID (compatible con Gmail, Outlook, etc.)
        if (!string.IsNullOrWhiteSpace(mensaje.FirmaImagePath) && File.Exists(mensaje.FirmaImagePath))
        {
            var recurso = builder.LinkedResources.Add(mensaje.FirmaImagePath);
            recurso.ContentId = "email-firma";
            recurso.ContentDisposition = new MimeKit.ContentDisposition(MimeKit.ContentDisposition.Inline);
        }

        mime.Body = builder.ToMessageBody();

        using var client = NuevoSmtp();
        await client.ConnectAsync(SmtpHost, SmtpPort, SecureSocketOptions.StartTls);
        await client.AuthenticateAsync(usuario, password);
        await client.SendAsync(mime);
        await client.DisconnectAsync(true);

        // Registro de auditoría en el servidor (tabla logs, categoría "Correo"): cada correo que
        // sale de la app queda con remitente, destinatarios y asunto, aunque falle la copia en Enviados.
        await _logger.LogInformationAsync(
            $"Correo enviado por {usuario} | Para: {string.Join(", ", mensaje.Para)}"
            + (mensaje.CC.Count > 0 ? $" | CC: {string.Join(", ", mensaje.CC)}" : string.Empty)
            + (mensaje.CCO.Count > 0 ? $" | CCO: {string.Join(", ", mensaje.CCO)}" : string.Empty)
            + $" | Asunto: {mensaje.Asunto} | Adjuntos: {mensaje.Adjuntos.Count}",
            nameof(EmailService), nameof(SendEmailAsync), categoria: "Correo");

        // Guardar copia en Enviados y en Clientes/{CarpetaCliente} en segundo plano, para no
        // bloquear la pantalla. Si falla, se registra en el servidor y se avisa al usuario.
        _ = Task.Run(() => GuardarCopiasAsync(usuario, password, mime, mensaje));
    }

    private async Task GuardarCopiasAsync(string usuario, string password, MimeMessage mime, EmailMessage mensaje)
    {
        var paso = "conectar al buzón";
        try
        {
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var imap = NuevoImap();
            imap.Timeout = 20000;

            await imap.ConnectAsync(ImapHost, ImapPort, SecureSocketOptions.SslOnConnect, cts.Token);
            paso = "iniciar sesión en el buzón";
            await imap.AuthenticateAsync(usuario, password, cts.Token);

            paso = "localizar la carpeta Enviados";
            var sentFolder = await ObtenerCarpetaEnviadosAsync(imap, cts.Token);
            paso = $"guardar la copia en \"{sentFolder.FullName}\"";
            await sentFolder.AppendAsync(mime, MessageFlags.Seen, cts.Token);

            if (!string.IsNullOrWhiteSpace(mensaje.CarpetaCliente))
            {
                paso = "guardar la copia en la carpeta del cliente";
                var separador = imap.PersonalNamespaces[0].DirectorySeparator;
                var charsInvalidos = Path.GetInvalidFileNameChars();
                var safeNombre = mensaje.CarpetaCliente;
                if (separador != '\0')
                    safeNombre = safeNombre.Replace(separador, '-');
                safeNombre = string.Concat(safeNombre.Split(charsInvalidos));

                var personal = imap.GetFolder(imap.PersonalNamespaces[0]);

                // Buscar o crear carpeta "Clientes" (isMessageFolder: true para compatibilidad)
                var subcarpetas = await personal.GetSubfoldersAsync(false, cts.Token);
                var clientesFolder = subcarpetas.FirstOrDefault(f => f.Name == "Clientes");
                clientesFolder ??= await personal.CreateAsync("Clientes", true, cts.Token);

                // Buscar o crear subcarpeta del cliente
                var subcarpetasCliente = await clientesFolder.GetSubfoldersAsync(false, cts.Token);
                var clienteFolder = subcarpetasCliente.FirstOrDefault(f => f.Name == safeNombre);
                clienteFolder ??= await clientesFolder.CreateAsync(safeNombre, true, cts.Token);

                await clienteFolder.AppendAsync(mime, MessageFlags.Seen, cts.Token);
            }

            await imap.DisconnectAsync(true, cts.Token);
        }
        catch (Exception ex)
        {
            // El correo ya salió por SMTP; lo que falló es la copia. Se deja rastro y se avisa.
            try
            {
                await _logger.LogErrorAsync(
                    $"El correo \"{mensaje.Asunto}\" para {string.Join(", ", mensaje.Para)} SÍ se envió, pero no se pudo {paso} de {usuario}",
                    ex, nameof(EmailService), nameof(GuardarCopiasAsync), categoria: "Correo");
                await _notificacionService.MostrarNotificacionAsync(
                    "Error: copia de correo no guardada",
                    $"El correo \"{mensaje.Asunto}\" sí se envió, pero no se pudo {paso}: {ex.Message}");
            }
            catch { /* el aviso nunca debe tumbar la app */ }
        }
    }

    /// <summary>
    /// Carpeta de enviados del buzón: la que el servidor marca como \\Sent y, si no marca
    /// ninguna, la primera con un nombre conocido.
    /// </summary>
    private static async Task<IMailFolder> ObtenerCarpetaEnviadosAsync(ImapClient imap, System.Threading.CancellationToken token)
    {
        if ((imap.Capabilities & (ImapCapabilities.SpecialUse | ImapCapabilities.XList)) != 0)
        {
            var marcada = imap.GetFolder(SpecialFolder.Sent);
            if (marcada != null)
                return marcada;
        }

        var nombres = new[] { "Sent", "Enviados", "Sent Items", "Sent Messages", "INBOX.Sent", "Elementos enviados" };
        var personal = imap.GetFolder(imap.PersonalNamespaces[0]);
        var carpetas = await personal.GetSubfoldersAsync(true, token);
        return carpetas.FirstOrDefault(f => nombres.Contains(f.FullName, StringComparer.OrdinalIgnoreCase)
                                         || nombres.Contains(f.Name, StringComparer.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("El buzón no tiene una carpeta de enviados reconocible.");
    }

    // -------------------------------------------------------------------------
    // Recibir correos (IMAP)
    // -------------------------------------------------------------------------

    public async Task<List<EmailMessage>> GetEmailsAsync(int cantidad = 50, bool soloNoLeidos = false)
    {
        var (usuario, password) = await ObtenerCredencialesAsync();
        var resultado = new List<EmailMessage>();

        using var client = NuevoImap();
        await client.ConnectAsync(ImapHost, ImapPort, SecureSocketOptions.SslOnConnect);
        await client.AuthenticateAsync(usuario, password);

        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadOnly);

        // Obtener los índices de los mensajes más recientes
        var total = inbox.Count;
        var inicio = Math.Max(0, total - cantidad);

        for (int i = total - 1; i >= inicio; i--)
        {
            var summary = await inbox.FetchAsync(i, i, MessageSummaryItems.Flags | MessageSummaryItems.Envelope);
            if (summary.Count == 0) continue;

            var s = summary[0];

            // Filtrar no leídos si se solicita
            if (soloNoLeidos && s.Flags.HasValue && s.Flags.Value.HasFlag(MessageFlags.Seen))
                continue;

            var message = await inbox.GetMessageAsync(i);

            resultado.Add(new EmailMessage
            {
                MessageId = message.MessageId,
                De = message.From?.Mailboxes?.FirstOrDefault()?.Address,
                Para = message.To.Mailboxes.Select(m => m.Address).ToList(),
                CC = message.Cc.Mailboxes.Select(m => m.Address).ToList(),
                Asunto = message.Subject ?? string.Empty,
                CuerpoTexto = message.TextBody,
                CuerpoHtml = message.HtmlBody,
                Fecha = message.Date,
                Leido = s.Flags.HasValue && s.Flags.Value.HasFlag(MessageFlags.Seen)
            });
        }

        await client.DisconnectAsync(true);
        return resultado;
    }
}
