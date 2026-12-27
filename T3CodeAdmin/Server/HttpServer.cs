using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Services;

namespace T3CodeAdmin.Server;

/// <summary>Входящий HTTP-запрос (метод, путь, заголовки, тело).</summary>
public sealed class HttpRequest
{
    public string Method { get; set; } = "";
    public string Path { get; set; } = "";
    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Body { get; set; } = "";
}

/// <summary>Ответ HTTP.</summary>
public sealed class HttpResponse
{
    public int StatusCode { get; set; } = 200;
    public string ReasonPhrase { get; set; } = "OK";
    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public byte[] Body { get; set; } = Array.Empty<byte>();

    public void AddHeader(string name, string value) => Headers[name] = value;

    public void Write(Stream stream)
    {
        var sb = new StringBuilder();
        // Статус-строка: сначала версия, потом код и причина ("HTTP/1.1 200 OK").
        sb.Append("HTTP/1.1 ").Append(StatusCode).Append(' ').Append(ReasonPhrase).Append("\r\n");
        foreach (var h in Headers) sb.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
        // Всегда указываем Content-Length, чтобы клиент знал размер тела.
        sb.Append("Content-Length: ").Append(Body.Length).Append("\r\n");
        sb.Append("Connection: close\r\n"); // Простой и надёжный режим для админки.
        sb.Append("\r\n");

        var head = Encoding.UTF8.GetBytes(sb.ToString());
        stream.Write(head, 0, head.Length);
        if (Body.Length > 0) stream.Write(Body, 0, Body.Length);
        stream.Flush();
    }

    public static HttpResponse Json(int status, object payload)
    {
        var bytes = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        var r = new HttpResponse { StatusCode = status, ReasonPhrase = status == 200 ? "OK" : status == 401 ? "Unauthorized" : status == 404 ? "Not Found" : "Bad Request" };
        r.AddHeader("Content-Type", "application/json; charset=utf-8");
        r.Body = bytes;
        return r;
    }

    public static HttpResponse Redirect(string location)
    {
        var r = new HttpResponse { StatusCode = 302, ReasonPhrase = "Found" };
        r.AddHeader("Location", location);
        r.Body = Array.Empty<byte>();
        return r;
    }
}

/// <summary>
/// Минимальный HTTP/1.1 сервер на базе TcpListener (без ASP.NET Core / Kestrel).
/// Поддерживает keep-alive, static-файлы из wwwroot и обработку API через делегат.
/// </summary>
public sealed class HttpServer : IDisposable
{
    private readonly ILogger<HttpServer> _log;
    private readonly IPAddress _address;
    private readonly int _port;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    /// <summary>Живые соединения: при остановке закрываем их, иначе простаивающий
    /// keep-alive навсегда виснет на синхронном Read и блокирует завершение сервера.</summary>
    private readonly List<TcpClient> _clients = new();
    private readonly object _clientsLock = new();

    /// <summary>Делегат обработки "приложенийых" запросов (не static-файлов).</summary>
    public Func<HttpRequest, HttpResponse>? OnRequest { get; set; }

    public HttpServer(ILogger<HttpServer> log, IPAddress address, int port)
    {
        _log = log;
        _address = address;
        _port = port;
    }

    public int Port => _port;

    /// <summary>
    /// Запускает приём подключений. Блокирует до остановки сервера или отмены токена.
    /// Если привязка к порту не удалась (порт занят), бросает SocketException.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        var listener = new TcpListener(_address, _port);
        try
        {
            listener.Start();
        }
        catch (SocketException ex)
        {
            _log.LogError(ex, "Не удалось привязать HTTP-сервер к порту {Port}", _port);
            throw;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _listener = listener;
        _log.LogInformation("HTTP-сервер слушает {Address}:{Port}", _address, _port);

        // При отмене токена рывком закрываем listener и живые соединения:
        // иначе AcceptTcpClient и простаивающие keep-alive Read навсегда заблокируют остановку.
        using var cancelReg = cancellationToken.Register(() =>
        {
            try { listener.Stop(); } catch { /* ignore */ }
            lock (_clientsLock)
            {
                foreach (var c in _clients)
                {
                    try { c.Close(); } catch { /* ignore */ }
                }
            }
        });

        var tasks = new List<Task>();
        while (!_cts.IsCancellationRequested)
        {
            TcpClient? client;
            try
            {
                client = listener.AcceptTcpClient();
            }
            catch (SocketException) when (_cts.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) { break; }

            var t = Task.Run(() => HandleConnection(client!, _cts.Token));
            lock (_clientsLock) _clients.Add(client!);
            tasks.Add(t);
        }

        _log.LogInformation("[shutdown] accept loop exited, waiting {N} connection tasks", tasks.Count);
        foreach (var t in tasks) t.GetAwaiter().GetResult();
        _log.LogInformation("[shutdown] all connection tasks done");
        _log.LogInformation("HTTP-сервер остановлен");
    }

    private void HandleConnection(TcpClient client, CancellationToken ct)
    {
        try
        {
            using var stream = client.GetStream();
            var _ = client; // keep reference alive until finally disposes it
            // Максимум N запросов на соединение (keep-alive).
            for (var i = 0; i < 200 && !ct.IsCancellationRequested; )
            {
                var request = TryReadRequest(stream);
                if (request is null) break; // клиент закрыл или ошибка парсинга

                HttpResponse? response = null;
                try
                {
                    response = OnRequest?.Invoke(request) ?? HttpResponse.Json(404, new { error = "not handled" });
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Ошибка обработки запроса {Method} {Path}", request.Method, request.Path);
                    response = HttpResponse.Json(500, new { error = "internal server error" });
                }

                response.Write(stream);
                i++;
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Проблема с подключением");
        }
        finally
        {
            lock (_clientsLock) _clients.Remove(client);
            client.Dispose();
        }
    }

    /// <summary>Читает один HTTP-запрос из потока. Возвращает null при ошибке/закрытии.</summary>
    private HttpRequest? TryReadRequest(Stream stream)
    {
        var buffer = new MemoryStream();
        var headerDone = false;
        // Заголовки — локальные для каждого запроса: общий словарь между потоками
        // соединений ломался при конкурентной записи (зависание на чтении запроса).
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Буфер чтения обязан быть ненулевого размера:
        // stream.Read(buf, 0, 0) всегда возвращает 0, что ломало приём запросов.
        byte[] lineBuf = new byte[8192];

        while (true)
        {
            int read;
            try
            {
                read = stream.Read(lineBuf, 0, lineBuf.Length);
            }
            catch (Exception)
            {
                return null; // обрыв соединения
            }

            if (read <= 0) return null;
            buffer.Write(lineBuf, 0, read);

            var text = Encoding.ASCII.GetString(buffer.ToArray());
            int crlf = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (!headerDone && crlf >= 0)
            {
                headerDone = true;
                ParseHeaders(text.Substring(0, crlf), headers);
                // Читаем тело по Content-Length.
                if (long.TryParse(GetHeader(headers, "Content-Length"), out var len) && len > 0)
                {
                    // Тело начинается после заголовков (crlfIndex + 4 байт на \r\n\r\n):
                    // условие len + 4 обрезало бы тело при длинных заголовках.
                    while (buffer.Length < crlf + 4 + len)
                    {
                        int r2;
                        try { r2 = stream.Read(lineBuf, 0, lineBuf.Length); }
                        catch { return null; }
                        if (r2 <= 0) return null;
                        buffer.Write(lineBuf, 0, r2);
                    }
                }
                break;
            }

            // Увеличиваем буфер, если строка длиннее текущей.
            if (read == lineBuf.Length)
            {
                Array.Resize(ref lineBuf, lineBuf.Length * 2);
            }
        }

        var headerText = Encoding.ASCII.GetString(buffer.ToArray());
        var crlfIndex = headerText.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var head = headerText.Substring(0, crlfIndex).Trim();
        var lines = head.Split('\n');

        var request = new HttpRequest();
        // Первая строка: METHOD PATH VERSION
        var first = lines[0].Split(' ', 3);
        if (first.Length < 2) return null;
        request.Method = first[0].ToUpperInvariant();
        request.Path = DecodePath(first[1]);

        for (var i = 1; i < lines.Length; i++)
        {
            var kv = lines[i];
            var idx = kv.IndexOf(':');
            if (idx > 0)
            {
                var key = kv.Substring(0, idx).Trim();
                var val = kv.Substring(idx + 1).Trim();
                request.Headers[key] = val;
            }
        }

        ConsoleLog.WriteConsoleOnly("DBG REQ " + request.Method + " " + request.Path + " bodylen=" + buffer.Length);
        request.Body = Encoding.UTF8.GetString(buffer.ToArray()[(4 + crlfIndex)..]);
        return request;
    }

    private static void ParseHeaders(string headerText, Dictionary<string, string> headers)
    {
        var lines = headerText.Split('\n');
        foreach (var line in lines)
        {
            var idx = line.IndexOf(':');
            if (idx > 0)
            {
                var key = line.Substring(0, idx).Trim();
                var val = line.Substring(idx + 1).Trim();
                headers[key] = val;
            }
        }
    }

    private static string GetHeader(Dictionary<string, string> headers, string name) =>
        headers.TryGetValue(name, out var v) ? v : "";

    /// <summary>Декодирует URL-путь (percent-decoding).</summary>
    private static string DecodePath(string path)
    {
        try { return WebUtility.UrlDecode(path); }
        catch { return path; }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* ignore */ }
        // Разрывает живые соединения, чтобы простаивающие Read не держали остановку.
        lock (_clientsLock)
        {
            foreach (var c in _clients)
            {
                try { c.Close(); } catch { /* ignore */ }
            }
            _clients.Clear();
        }
        _cts?.Dispose();
    }
}
