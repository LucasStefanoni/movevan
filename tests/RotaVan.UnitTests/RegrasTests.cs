using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Identity.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.UnitTests;

public class CpfTests
{
    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    [InlineData("111.444.777-35")]
    public void Aceita_cpf_valido_com_ou_sem_mascara(string cpf) => Assert.True(Cpf.EhValido(cpf));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("529.982.247-24")] // dígito verificador errado
    [InlineData("111.111.111-11")] // sequência repetida
    [InlineData("1234567890")]     // 10 dígitos
    [InlineData("abc.def.ghi-jk")]
    public void Rejeita_cpf_invalido(string? cpf) => Assert.False(Cpf.EhValido(cpf));

    [Fact]
    public void Normaliza_removendo_pontuacao() => Assert.Equal("52998224725", Cpf.Normalizar(" 529.982.247-25 "));
}

public class EmailTests
{
    [Theory]
    [InlineData("pai@exemplo.com.br", true)]
    [InlineData("  pai@exemplo.com ", true)]
    [InlineData("sem-arroba.com", false)]
    [InlineData("pai@localhost", false)]
    [InlineData("", false)]
    public void Valida_formato(string email, bool esperado) => Assert.Equal(esperado, Email.EhValido(email));

    [Fact]
    public void Normaliza_para_comparacao() => Assert.Equal("PAI@EXEMPLO.COM", Email.Normalizar(" Pai@Exemplo.com "));
}

public class PoliticaSenhaTests
{
    [Theory]
    [InlineData("abc12345", true)]
    [InlineData("curta1", false)]
    [InlineData("somenteletras", false)]
    [InlineData("12345678", false)]
    [InlineData(null, false)]
    public void Valida_senha(string? senha, bool valida) => Assert.Equal(valida, PoliticaSenha.Validar(senha) is null);
}

public class TokenSeguroTests
{
    [Fact]
    public void Gera_tokens_distintos_com_alta_entropia()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => TokenSeguro.Gerar()).ToHashSet();
        Assert.Equal(100, tokens.Count);
        Assert.All(tokens, t => Assert.Equal(43, t.Length)); // 32 bytes em base64url sem padding
    }

    [Fact]
    public void Hash_e_deterministico_e_tem_64_caracteres()
    {
        var hash = TokenSeguro.Hash("abc");
        Assert.Equal(hash, TokenSeguro.Hash("abc"));
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, TokenSeguro.Hash("abd"));
    }
}

public class UsuarioTests
{
    private static Usuario NovoPendente() =>
        new("Maria Silva", "maria@exemplo.com", "52998224725", "hash", TipoUsuario.RESPONSAVEL, DateTime.UtcNow);

    [Fact]
    public void Novo_cadastro_nasce_pendente_com_email_normalizado()
    {
        var usuario = NovoPendente();
        Assert.Equal(StatusCadastro.PENDENTE, usuario.StatusCadastro);
        Assert.Equal("MARIA@EXEMPLO.COM", usuario.EmailNormalizado);
    }

    [Fact]
    public void Aprovar_registra_administrador_e_data()
    {
        var usuario = NovoPendente();
        var agora = DateTime.UtcNow;
        usuario.Aprovar(administradorId: 7, agora);

        Assert.Equal(StatusCadastro.APROVADO, usuario.StatusCadastro);
        Assert.Equal(7, usuario.AprovadoPorUsuarioId);
        Assert.Equal(agora, usuario.DataAprovacao);
    }

    [Fact]
    public void Nao_aprova_nem_rejeita_cadastro_ja_decidido()
    {
        var usuario = NovoPendente();
        usuario.Aprovar(1, DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => usuario.Aprovar(1, DateTime.UtcNow));
        Assert.Throws<InvalidOperationException>(() => usuario.Rejeitar(1, "motivo válido", DateTime.UtcNow));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("curt")]
    public void Rejeitar_exige_motivo(string motivo) =>
        Assert.Throws<ArgumentException>(() => NovoPendente().Rejeitar(1, motivo, DateTime.UtcNow));

    [Fact]
    public void Rejeitar_registra_motivo_e_responsavel()
    {
        var usuario = NovoPendente();
        usuario.Rejeitar(3, "  Documento ilegível ", DateTime.UtcNow);

        Assert.Equal(StatusCadastro.REJEITADO, usuario.StatusCadastro);
        Assert.Equal("Documento ilegível", usuario.MotivoReprovacao);
        Assert.Equal(3, usuario.RejeitadoPorUsuarioId);
        Assert.Null(usuario.AprovadoPorUsuarioId);
    }

    [Theory]
    [InlineData(StatusCadastro.PENDENTE, true)]
    [InlineData(StatusCadastro.REJEITADO, true)]
    [InlineData(StatusCadastro.APROVADO, true)]
    public void Cadastros_nao_bloqueados_podem_autenticar(StatusCadastro status, bool esperado)
    {
        var usuario = NovoPendente();
        if (status == StatusCadastro.APROVADO) usuario.Aprovar(1, DateTime.UtcNow);
        if (status == StatusCadastro.REJEITADO) usuario.Rejeitar(1, "motivo válido", DateTime.UtcNow);
        Assert.Equal(esperado, usuario.PodeAutenticar);
    }
}

public class ParametrosTests
{
    [Fact]
    public void Catalogo_contem_todos_os_parametros_do_apendice_A()
    {
        var chaves = CatalogoParametros.Todos.Select(p => p.Chave).ToHashSet();
        Assert.Equal(9, chaves.Count);
        Assert.Equal("20", CatalogoParametros.Obter(CatalogoParametros.MaxPassageirosPorMotorista)!.ValorInicial);
        Assert.Equal("10,5,2", CatalogoParametros.Obter(CatalogoParametros.EtaAlertThresholdsMinutes)!.ValorInicial);
    }

    [Fact]
    public void Valores_iniciais_respeitam_os_proprios_limites() =>
        Assert.All(CatalogoParametros.Todos, p => Assert.Null(p.Validar(p.ValorInicial)));

    [Theory]
    [InlineData("0")]
    [InlineData("61")]
    [InlineData("abc")]
    [InlineData("")]
    public void Capacidade_fora_do_limite_e_rejeitada(string valor) =>
        Assert.NotNull(CatalogoParametros.Obter(CatalogoParametros.MaxPassageirosPorMotorista)!.Validar(valor));

    [Fact]
    public void Lista_de_limiares_e_validada_e_normalizada_em_ordem_decrescente()
    {
        var definicao = CatalogoParametros.Obter(CatalogoParametros.EtaAlertThresholdsMinutes)!;
        Assert.Null(definicao.Validar("2, 10 ,5"));
        Assert.Equal("10,5,2", definicao.Normalizar("2, 10 ,5"));
        Assert.NotNull(definicao.Validar("5,5"));
        Assert.NotNull(definicao.Validar("10,x"));
    }
}

public class PaginacaoTests
{
    [Theory]
    [InlineData(0, 0, 1, 20)]
    [InlineData(3, 500, 3, 100)]
    [InlineData(2, 10, 2, 10)]
    public void Normaliza_pagina_e_tamanho(int pagina, int tamanho, int paginaEsperada, int tamanhoEsperado)
    {
        var request = new PaginaRequest(pagina, tamanho);
        Assert.Equal(paginaEsperada, request.PaginaNormalizada);
        Assert.Equal(tamanhoEsperado, request.TamanhoNormalizado);
    }
}
