using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace LightWireless;

public sealed record Aparelho(string Id, string Nome, string Categoria, string Chave, string Produto);

public sealed class ErroConta(string mensagem) : Exception(mensagem);

/// <summary>Login na conta Tuya por User Code + QR (o mesmo fluxo do LightWireless em Python, que usava o tuya-device-sharing-sdk):
/// a pessoa digita o User Code do app Smart Life/Tuya Smart, escaneia o QR no app e confirma; o programa lê UMA VEZ o id e a
/// chave local da lâmpada. Sem conta de desenvolvedor e sem senha. Depois disso tudo volta a ser local.
/// Usa o registro público do Home Assistant (client_id/schema abaixo); a Tuya diz que é provisório, então o "colar a chave" continua de reserva.
/// Nada de token, user code ou chave vai para o log.</summary>
public static class ContaTuya
{
    const string ClientId = "HA_3y9q4ak7g4ephrvke", Schema = "haauthorize", Base = "https://apigw.iotbing.com";
    public const string PrefixoQr = "tuyaSmart--qrLogin?token=";
    const int ValidadeQrS = 90, IntervaloMs = 2000, FalhasDeRede = 3;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static readonly string[] CodigosUserCode = ["USERCODE_INCORRECT", "USER_CODE_INCORRECT", "USERCODE_ERROR"];

    sealed record Sessao(string TerminalId, string Endpoint, string AccessToken, string RefreshToken);

    /// <summary>Faz o login inteiro. aoQr recebe o texto do QR (de novo, se o primeiro vencer). Lança ErroConta com texto pronto para a tela.</summary>
    public static async Task<List<Aparelho>> Entrar(string userCode, Action<string> aoQr, Action aoBuscando, Action<string> log, CancellationToken ct)
    {
        try
        {
            Sessao? s = null;
            for (int n = 1; n <= 2 && s == null; n++)
            {
                var token = await PedirQr(userCode, ct);
                aoQr(PrefixoQr + token);
                log($"conta Tuya: QR {n} gerado");
                s = await Esperar(token, userCode, log, ct);
            }
            if (s == null) throw new ErroConta("O QR expirou sem a confirmação no app. Gere um novo.");
            log("conta Tuya: login confirmado no app");
            aoBuscando();
            var lista = await LerConta(s, ct);
            log($"conta Tuya: {lista.Count} aparelho(s)");
            return lista;
        }
        catch (ErroConta) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            log($"conta Tuya: sem rede ({e.GetType().Name})");
            throw new ErroConta("Sem conexão com a Tuya. O PC está na internet? Tente de novo.");
        }
        catch (Exception e)
        {
            log($"conta Tuya: erro inesperado ({e.GetType().Name})");
            throw new ErroConta("A Tuya respondeu algo que o programa não entendeu. Tente de novo.");
        }
    }

    static async Task<string> PedirQr(string userCode, CancellationToken ct)
    {
        var url = $"{Base}/v1.0/m/life/home-assistant/qrcode/tokens?clientid={ClientId}&usercode={Uri.EscapeDataString(userCode)}&schema={Schema}";
        using var r = await Http.PostAsync(url, null, ct);
        var j = JsonNode.Parse(await r.Content.ReadAsStringAsync(ct));
        if (j?["success"]?.GetValue<bool>() != true)
        {
            var msg = j?["msg"]?.ToString() ?? "";
            throw new ErroConta($"A Tuya recusou o User Code{(msg != "" ? $" ({msg})" : "")}. Confira no app e digite de novo.");
        }
        var tk = j["result"]?["qrcode"]?.ToString();
        return string.IsNullOrEmpty(tk) ? throw new ErroConta("A Tuya não mandou o QR. Tente de novo.") : tk;
    }

    /// <summary>null = o QR venceu sem confirmação.</summary>
    static async Task<Sessao?> Esperar(string token, string userCode, Action<string> log, CancellationToken ct)
    {
        var fim = DateTime.UtcNow.AddSeconds(ValidadeQrS);
        int falhas = 0; var vistos = new HashSet<string>();
        while (DateTime.UtcNow < fim)
        {
            await Task.Delay(IntervaloMs, ct);
            JsonNode? j;
            try
            {
                var url = $"{Base}/v1.0/m/life/home-assistant/qrcode/tokens/{Uri.EscapeDataString(token)}?clientid={ClientId}&usercode={Uri.EscapeDataString(userCode)}";
                using var r = await Http.GetAsync(url, ct);
                j = JsonNode.Parse(await r.Content.ReadAsStringAsync(ct));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
            {
                if (ct.IsCancellationRequested) throw;
                if (++falhas >= FalhasDeRede) throw;
                continue;
            }
            falhas = 0;
            if (j?["success"]?.GetValue<bool>() == true)
            {
                var res = j["result"];
                string T(string k) => res?[k]?.ToString() ?? "";
                if (T("terminal_id") == "" || T("endpoint") == "" || T("access_token") == "")
                    throw new ErroConta("O login voltou incompleto da Tuya. Tente de novo.");
                return new Sessao(T("terminal_id"), T("endpoint"), T("access_token"), T("refresh_token"));
            }
            var code = j?["code"]?.ToString() ?? "";
            if (code != "" && vistos.Add(code)) log($"conta Tuya: espera, servidor disse {code}");
            if (CodigosUserCode.Contains(code)) throw new ErroConta("A Tuya recusou o User Code durante a espera. Confira no app e digite de novo.");
        }
        return null;
    }

    static async Task<List<Aparelho>> LerConta(Sessao s, CancellationToken ct)
    {
        var api = new Api(s);
        try
        {
            var lista = new List<Aparelho>(); var vistos = new HashSet<string>();
            var casas = await api.Chamar(HttpMethod.Get, "/v1.0/m/life/users/homes", null, null, ct) as JsonArray;
            foreach (var casa in casas ?? [])
            {
                var dono = casa?["ownerId"]?.ToString();
                if (string.IsNullOrEmpty(dono)) continue;
                var r = await api.Chamar(HttpMethod.Get, "/v1.0/m/life/ha/home/devices", new JsonObject { ["homeId"] = dono }, null, ct) as JsonArray;
                foreach (var it in r ?? [])
                {
                    var id = it?["id"]?.ToString();
                    if (string.IsNullOrEmpty(id) || !vistos.Add(id)) continue;
                    lista.Add(new Aparelho(id, it?["name"]?.ToString() ?? it?["product_name"]?.ToString() ?? "", it?["category"]?.ToString() ?? "",
                        it?["local_key"]?.ToString() ?? "", it?["product_name"]?.ToString() ?? ""));
                }
            }
            return lista.OrderBy(a => a.Categoria == "dj" ? 0 : 1).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        finally
        {
            try   // expira o token do terminal: o login some da conta
            {
                await api.Chamar(HttpMethod.Post, "/v1.0/m/token/terminal/expire", null,
                    new JsonObject { ["accessToken"] = s.AccessToken, ["terminalId"] = s.TerminalId }, CancellationToken.None);
            }
            catch { }
        }
    }

    /// <summary>"" se a chave serve; senão o motivo.</summary>
    public static string ChaveValida(string chave) =>
        chave == "" ? "A conta não devolveu a chave desse aparelho (acontece com aparelho compartilhado por outra conta: entre com a conta dona da lâmpada)."
        : chave.Length != 16 ? $"A chave veio com {chave.Length} caracteres (o normal é 16). Tente de novo; se repetir, cole a chave à mão."
        : "";

    // ---- chamadas assinadas e cifradas da API do app (iguais às do customerapi do SDK)
    sealed class Api(Sessao s)
    {
        static readonly HttpClient Cli = new() { Timeout = TimeSpan.FromSeconds(30) };
        const string Letras = "ABCDEFGHJKMNPQRSTWXYZabcdefhijkmnprstwxyz2345678";

        public async Task<JsonNode?> Chamar(HttpMethod metodo, string caminho, JsonObject? query, JsonObject? corpo, CancellationToken ct)
        {
            var rid = Guid.NewGuid().ToString();
            var hashKey = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(rid + s.RefreshToken)));
            var segredo = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(rid), Encoding.UTF8.GetBytes(hashKey)))[..16];
            string qEnc = query is { Count: > 0 } ? Cifrar(query.ToJsonString(), segredo) : "";
            string bEnc = corpo is { Count: > 0 } ? Cifrar(corpo.ToJsonString(), segredo) : "";
            var t = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var cab = new (string k, string v)[] { ("X-appKey", ClientId), ("X-requestId", rid), ("X-sid", ""), ("X-time", t), ("X-token", s.AccessToken) };
            var sb = new StringBuilder();
            foreach (var (k, v) in cab) if (v != "") sb.Append(k).Append('=').Append(v).Append("||");
            var assinar = sb.ToString()[..^2] + qEnc + bEnc;
            var sign = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(hashKey), Encoding.UTF8.GetBytes(assinar)));

            var url = s.Endpoint + caminho + (qEnc != "" ? "?encdata=" + Uri.EscapeDataString(qEnc) : "");
            using var req = new HttpRequestMessage(metodo, url);
            foreach (var (k, v) in cab) req.Headers.TryAddWithoutValidation(k, v);
            req.Headers.TryAddWithoutValidation("X-sign", sign);
            if (bEnc != "") req.Content = new StringContent(new JsonObject { ["encdata"] = bEnc }.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await Cli.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) throw new ErroConta($"A Tuya respondeu com erro {(int)resp.StatusCode}. Tente de novo.");
            var ret = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (ret?["success"]?.GetValue<bool>() != true) throw new ErroConta($"A Tuya recusou o pedido ({ret?["code"]}: {ret?["msg"]}).");
            var cifrado = ret["result"]?.ToString();
            if (string.IsNullOrEmpty(cifrado)) return null;
            var txt = Decifrar(cifrado, segredo);
            try { return JsonNode.Parse(txt); } catch { return JsonValue.Create(txt); }
        }

        static string Cifrar(string txt, string segredo)
        {
            var nonce = new byte[12];
            for (int i = 0; i < 12; i++) nonce[i] = (byte)Letras[RandomNumberGenerator.GetInt32(Letras.Length)];
            var dados = Encoding.UTF8.GetBytes(txt); var ct = new byte[dados.Length]; var tag = new byte[16];
            using (var g = new AesGcm(Encoding.UTF8.GetBytes(segredo), 16)) g.Encrypt(nonce, dados, ct, tag);
            return Convert.ToBase64String(nonce) + Convert.ToBase64String([.. ct, .. tag]);
        }

        static string Decifrar(string b64, string segredo)
        {
            var b = Convert.FromBase64String(b64);
            var nonce = b[..12]; var ct = b[12..^16]; var tag = b[^16..]; var pt = new byte[ct.Length];
            using (var g = new AesGcm(Encoding.UTF8.GetBytes(segredo), 16)) g.Decrypt(nonce, ct, tag, pt);
            return Encoding.UTF8.GetString(pt);
        }
    }
}
