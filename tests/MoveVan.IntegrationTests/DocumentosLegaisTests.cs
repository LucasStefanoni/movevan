using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Legal.Application;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

/// <summary>
/// Publicação de Termos de Uso e Política de Privacidade pelo administrador (spec seção 10: documentos versionados,
/// um vigente por tipo, aceite da versão vigente no cadastro; decisões administrativas auditadas).
/// </summary>
[Collection(ApiCollection.Nome)]
public class DocumentosLegaisTests(ApiFactory api)
{
    private static string Texto(string marca) =>
        $"{marca} — texto de teste da política de privacidade do MoveVan, com tamanho suficiente para ser aceito.";

    [Fact]
    public async Task Publicar_nova_versao_substitui_a_vigente_e_e_auditada()
    {
        var admin = await api.ClienteAdminAsync();
        var vigenteAntes = (await api.DocumentosVigentesAsync()).ToHashSet();
        var versao = $"t{Random.Shared.Next(100000, 999999)}";

        var resposta = await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais",
            new { tipoDocumento = "POLITICA_PRIVACIDADE", versao, conteudo = Texto(versao) });
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);
        var publicado = (await resposta.Content.ReadFromJsonAsync<DocumentoLegalAdminDto>(ApiFactory.Json))!;
        Assert.True(publicado.Ativo);

        var vigentes = (await api.CreateClient()
            .GetFromJsonAsync<List<DocumentoLegalDto>>("/api/v1/legal/documentos-vigentes", ApiFactory.Json))!;
        var privacidade = Assert.Single(vigentes, d => d.TipoDocumento == TipoDocumentoLegal.POLITICA_PRIVACIDADE);
        Assert.Equal(versao, privacidade.Versao);
        Assert.Single(vigentes, d => d.TipoDocumento == TipoDocumentoLegal.TERMOS_USO);
        Assert.DoesNotContain(publicado.Id, vigenteAntes);

        var todas = (await admin.GetFromJsonAsync<List<DocumentoLegalAdminDto>>("/api/v1/admin/documentos-legais", ApiFactory.Json))!;
        Assert.Single(todas, d => d.TipoDocumento == TipoDocumentoLegal.POLITICA_PRIVACIDADE && d.Ativo);
        Assert.Contains(todas, d => d.TipoDocumento == TipoDocumentoLegal.POLITICA_PRIVACIDADE && !d.Ativo);

        var auditado = await api.ComBancoAsync(db =>
            db.Auditorias.AnyAsync(a => a.Acao == "DOCUMENTO_LEGAL_PUBLICADO" && a.EntidadeId == publicado.Id.ToString()));
        Assert.True(auditado);
    }

    [Fact]
    public async Task Cadastro_exige_aceite_da_versao_nova()
    {
        var admin = await api.ClienteAdminAsync();
        var antigos = await api.DocumentosVigentesAsync();
        var versao = $"c{Random.Shared.Next(100000, 999999)}";
        await ApiFactory.Garantir(await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais",
            new { tipoDocumento = "TERMOS_USO", versao, conteudo = Texto(versao) }), HttpStatusCode.Created);

        // Aceitar só as versões antigas não basta.
        var anonimo = api.CreateClient();
        var recusado = await anonimo.PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL", nomeCompleto = "Teste Aceite Antigo", email = $"aceite{Guid.NewGuid():N}@movevan.test",
            cpf = GeradorCpf.Novo(), telefone = "(11) 98765-4321", senha = "Senha12345", documentosAceitos = antigos
        });
        Assert.Equal(HttpStatusCode.BadRequest, recusado.StatusCode);

        // Com as vigentes, o cadastro passa (RegistrarAsync lê as vigentes a cada chamada).
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        Assert.True(conta.Id > 0);
    }

    [Fact]
    public async Task Versao_repetida_conflita_e_dados_invalidos_sao_recusados()
    {
        var admin = await api.ClienteAdminAsync();
        var versao = $"r{Random.Shared.Next(100000, 999999)}";
        var corpo = new { tipoDocumento = "POLITICA_PRIVACIDADE", versao, conteudo = Texto(versao) };
        await ApiFactory.Garantir(await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais", corpo), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais", corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais",
            new { tipoDocumento = "POLITICA_PRIVACIDADE", versao = "x1", conteudo = "curto" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/admin/documentos-legais",
            new { versao = "x2", conteudo = Texto("sem tipo") })).StatusCode);
    }

    [Fact]
    public async Task So_administrador_publica()
    {
        var responsavel = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var resposta = await responsavel.PostAsJsonAsync("/api/v1/admin/documentos-legais",
            new { tipoDocumento = "TERMOS_USO", versao = "intruso", conteudo = Texto("intruso") });
        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);

        var anonimo = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync("/api/v1/admin/documentos-legais")).StatusCode);
    }
}
