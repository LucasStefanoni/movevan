using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.UnitTests;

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

public class CelularTests
{
    [Theory]
    [InlineData("(11) 98765-4321", "11987654321")]
    [InlineData("11987654321", "11987654321")]
    [InlineData("+55 21 99999-0000", "21999990000")]
    public void Normaliza_celular_valido(string entrada, string esperado) =>
        Assert.Equal(esperado, Celular.Normalizar(entrada));

    [Theory]
    [InlineData(null)]
    [InlineData("1187654321")]   // fixo, 10 dígitos
    [InlineData("11887654321")]  // não começa com 9
    [InlineData("01987654321")]  // DDD inválido
    [InlineData("abc")]
    public void Rejeita_celular_invalido(string? entrada) => Assert.False(Celular.EhValido(entrada));
}

public class PlacaCepUfTests
{
    [Theory]
    [InlineData("abc-1234", "ABC1234")]
    [InlineData("ABC1D23", "ABC1D23")]
    [InlineData(" bra 2e19 ", "BRA2E19")]
    public void Normaliza_placas_validas(string entrada, string esperado) =>
        Assert.Equal(esperado, Placa.Normalizar(entrada));

    [Theory]
    [InlineData("AB12345")]
    [InlineData("ABCD123")]
    [InlineData("ABC12D3")]
    [InlineData("ABC123")]
    [InlineData(null)]
    public void Rejeita_placas_invalidas(string? entrada) => Assert.Null(Placa.Normalizar(entrada));

    [Theory]
    [InlineData("01310-100", "01310100")]
    [InlineData("01.310-100", "01310100")]
    [InlineData("0131010", null)]
    [InlineData("00000-000", null)]
    public void Normaliza_cep(string entrada, string? esperado) => Assert.Equal(esperado, Cep.Normalizar(entrada));

    [Theory]
    [InlineData(" sp ", "SP")]
    [InlineData("DF", "DF")]
    [InlineData("XX", null)]
    public void Normaliza_uf(string entrada, string? esperado) =>
        Assert.Equal(esperado, UnidadeFederativa.Normalizar(entrada));
}

public class ValidacoesPassageiroTests
{
    private static readonly DateTime Agora = new(2026, 11, 26, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Idade_usa_o_dia_de_hoje_em_sao_paulo()
    {
        // 01:00 UTC de 27/11 ainda é 26/11 em São Paulo (UTC-3).
        var madrugadaUtc = new DateTime(2026, 11, 27, 1, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 11, 26), MoveVan.Api.Modules.SchoolTransport.Application
            .ValidacoesSchoolTransport.HojeEmSaoPaulo(madrugadaUtc));
    }

    [Theory]
    [InlineData("2008-11-27", true)]  // 17 anos, faz 18 amanhã
    [InlineData("2008-11-26", false)] // faz 18 hoje
    [InlineData("2026-11-26", true)]  // nasceu hoje
    [InlineData("2026-11-27", false)] // futura
    public void Passageiro_deve_ser_menor_de_18(string nascimento, bool valido)
    {
        var erros = new Dictionary<string, string[]>();
        MoveVan.Api.Modules.SchoolTransport.Application.ValidacoesSchoolTransport
            .ValidarPassageiro("Ana Souza", DateOnly.Parse(nascimento), Agora, erros);
        Assert.Equal(valido, erros.Count == 0);
    }

    [Fact]
    public void Endereco_valido_e_normalizado_com_coordenadas_em_7_casas()
    {
        var erros = new Dictionary<string, string[]>();
        var dados = MoveVan.Api.Modules.SchoolTransport.Application.ValidacoesSchoolTransport.ValidarEndereco(
            new MoveVan.Api.Modules.SchoolTransport.Application.EnderecoRequest("01310-100", " Av. Paulista ", "1000",
                "", "Bela Vista", "São Paulo", "sp", null, null, null, null, null, -23.561350012m, -46.656340049m),
            erros);

        Assert.Empty(erros);
        Assert.Equal("01310100", dados!.Cep);
        Assert.Equal("Av. Paulista", dados.Logradouro);
        Assert.Null(dados.Complemento);
        Assert.Equal("BR", dados.Pais);
        Assert.Equal(-23.5613500m, dados.Latitude);
        Assert.Equal(-46.6563400m, dados.Longitude);
    }

    [Fact]
    public void Veiculo_aceita_ano_seguinte_mas_nao_dois_anos_a_frente()
    {
        var ok = new Dictionary<string, string[]>();
        MoveVan.Api.Modules.SchoolTransport.Application.ValidacoesSchoolTransport.ValidarVeiculo(
            new("Van", "ABC1D23", 2027, "Branca"), Agora, ok);
        var erro = new Dictionary<string, string[]>();
        MoveVan.Api.Modules.SchoolTransport.Application.ValidacoesSchoolTransport.ValidarVeiculo(
            new("Van", "ABC1D23", 2028, "Branca"), Agora, erro);

        Assert.Empty(ok);
        Assert.True(erro.ContainsKey("ano"));
    }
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
        new("Maria Silva", "maria@exemplo.com", "52998224725", "11987654321", "hash", TipoUsuario.RESPONSAVEL,
            DateTime.UtcNow);

    [Fact]
    public void Telefone_e_obrigatorio_para_responsavel_e_motorista() =>
        Assert.Throws<ArgumentException>(() =>
            new Usuario("Maria", "m@exemplo.com", "52998224725", null, "hash", TipoUsuario.MOTORISTA, DateTime.UtcNow));

    [Fact]
    public void Reenvio_de_cadastro_rejeitado_volta_para_pendente_e_limpa_rejeicao()
    {
        var usuario = NovoPendente();
        usuario.Rejeitar(3, "CPF não confere", DateTime.UtcNow);

        usuario.ReenviarCadastro("Maria S. Silva", "11144477735", "21987654321");

        Assert.Equal(StatusCadastro.PENDENTE, usuario.StatusCadastro);
        Assert.Equal("11144477735", usuario.Cpf);
        Assert.Null(usuario.MotivoReprovacao);
        Assert.Null(usuario.RejeitadoPorUsuarioId);
        Assert.Null(usuario.DataRejeicao);
    }

    [Fact]
    public void Somente_cadastro_rejeitado_pode_ser_reenviado() =>
        Assert.Throws<InvalidOperationException>(() => NovoPendente().ReenviarCadastro("Maria", "11144477735", "21987654321"));

    [Theory]
    [InlineData(StatusCadastro.BLOQUEADO)]
    [InlineData(StatusCadastro.DESATIVADO)]
    public void Conta_suspensa_nao_autentica_e_reativacao_volta_para_aprovado(StatusCadastro suspensao)
    {
        var usuario = NovoPendente();
        usuario.Aprovar(1, DateTime.UtcNow);

        usuario.Suspender(suspensao);
        Assert.False(usuario.PodeAutenticar);

        usuario.Reativar();
        Assert.Equal(StatusCadastro.APROVADO, usuario.StatusCadastro);
        Assert.True(usuario.PodeAutenticar);
    }

    [Fact]
    public void Reativacao_devolve_pendente_ou_rejeitado_conforme_historico()
    {
        var pendente = NovoPendente();
        pendente.Suspender(StatusCadastro.BLOQUEADO);
        pendente.Reativar();
        Assert.Equal(StatusCadastro.PENDENTE, pendente.StatusCadastro);

        var rejeitado = NovoPendente();
        rejeitado.Rejeitar(1, "motivo válido", DateTime.UtcNow);
        rejeitado.Suspender(StatusCadastro.DESATIVADO);
        rejeitado.Reativar();
        Assert.Equal(StatusCadastro.REJEITADO, rejeitado.StatusCadastro);
    }

    [Fact]
    public void Transicoes_invalidas_de_suspensao_sao_recusadas()
    {
        var usuario = NovoPendente();
        Assert.Throws<InvalidOperationException>(() => usuario.Reativar());

        usuario.Suspender(StatusCadastro.BLOQUEADO);
        Assert.Throws<InvalidOperationException>(() => usuario.Suspender(StatusCadastro.BLOQUEADO));

        usuario.Suspender(StatusCadastro.DESATIVADO);
        Assert.Throws<InvalidOperationException>(() => usuario.Suspender(StatusCadastro.BLOQUEADO));
        Assert.Throws<ArgumentException>(() => usuario.Suspender(StatusCadastro.APROVADO));
    }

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
        Assert.Equal(13, chaves.Count); // 9 do Apêndice A + 3 limites de GPS (spec seção 17) + retenção de conta excluída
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

public class ExclusaoContaUsuarioTests
{
    private static Usuario Aprovado(long id)
    {
        var u = new Usuario("Maria Silva", "maria@exemplo.com", "52998224725", "11987654321", "hash", TipoUsuario.RESPONSAVEL,
            DateTime.UtcNow);
        typeof(Usuario).GetProperty(nameof(Usuario.Id))!.SetValue(u, id);
        u.Aprovar(1, DateTime.UtcNow);
        return u;
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(42L)]
    [InlineData(999_999_999L)]
    public void Cpf_anonimo_tem_11_digitos_e_digito_verificador_invalido(long id)
    {
        var cpf = Usuario.CpfAnonimo(id);
        Assert.Equal(11, cpf.Length);
        Assert.True(cpf.All(char.IsAsciiDigit));
        Assert.False(Cpf.EhValido(cpf));
    }

    [Fact]
    public void Cpf_anonimo_e_unico_por_id() =>
        Assert.Equal(10_000, Enumerable.Range(1, 10_000).Select(i => Usuario.CpfAnonimo(i)).Distinct().Count());

    [Fact]
    public void Anonimizar_remove_dados_pessoais_e_desativa()
    {
        var u = Aprovado(42);
        var agora = DateTime.UtcNow;
        u.Anonimizar("novo-hash", agora);

        Assert.Equal(Usuario.NomeContaExcluida, u.NomeCompleto);
        Assert.Equal("excluido-42@movevan.invalid", u.Email);
        Assert.Equal(Email.Normalizar(u.Email), u.EmailNormalizado);
        Assert.Equal(Usuario.CpfAnonimo(42), u.Cpf);
        Assert.Equal("00000000000", u.Telefone);
        Assert.Equal("novo-hash", u.SenhaHash);
        Assert.Equal(StatusCadastro.DESATIVADO, u.StatusCadastro);
        Assert.Equal(agora, u.DataExclusao);
        Assert.False(u.PodeAutenticar);
    }

    [Fact]
    public void Conta_excluida_nao_e_reativada_nem_excluida_de_novo()
    {
        var u = Aprovado(7);
        u.Anonimizar("h", DateTime.UtcNow);
        Assert.Throws<InvalidOperationException>(u.Reativar);
        Assert.Throws<InvalidOperationException>(() => u.Suspender(StatusCadastro.BLOQUEADO));
        Assert.Throws<InvalidOperationException>(() => u.Anonimizar("h", DateTime.UtcNow));
    }

    [Fact]
    public void Administrador_nao_e_anonimizado()
    {
        var admin = Usuario.ProvisionarAdministrador("Admin", "admin@exemplo.com", "52998224725", "hash", DateTime.UtcNow);
        Assert.Throws<InvalidOperationException>(() => admin.Anonimizar("h", DateTime.UtcNow));
    }
}
