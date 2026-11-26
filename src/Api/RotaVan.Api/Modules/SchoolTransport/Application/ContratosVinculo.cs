using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.SchoolTransport.Domain;

namespace RotaVan.Api.Modules.SchoolTransport.Application;

public sealed record SolicitarVinculoRequest(long? PassageiroId, string? CodigoMotorista);

public sealed record VeiculoResumoDto(string Modelo, string Cor, string Placa);

/// <summary>Dados do motorista exibidos ao responsável — somente com vínculo APROVADO (decisão de privacidade).</summary>
public sealed record MotoristaParaResponsavelDto(string NomeCompleto, string? Telefone, VeiculoResumoDto? Veiculo);

/// <summary>Visão do responsável sobre um vínculo ou solicitação.</summary>
public sealed record VinculoDto(
    long Id,
    long PassageiroId,
    string PassageiroNome,
    string CodigoMotorista,
    StatusVinculo Status,
    DateTime DataSolicitacao,
    DateTime? DataAprovacao,
    DateTime? DataRejeicao,
    string? MotivoRejeicao,
    DateTime? DataCancelamento,
    DateTime? DataEncerramento,
    string? MotivoEncerramento,
    MotoristaParaResponsavelDto? Motorista);

/// <summary>ANTIGOS (padrão) atende a fila por ordem de chegada; RECENTES serve para consultar o histórico.</summary>
public enum OrdemVinculos
{
    ANTIGOS,
    RECENTES
}

public sealed record FiltroVinculosAdmin(
    StatusVinculo? Status, long? MotoristaId, long? PassageiroId, string? CodigoMotorista,
    OrdemVinculos Ordem = OrdemVinculos.ANTIGOS, int Pagina = 1, int TamanhoPagina = 20);

public sealed record VinculoResumoAdminDto(
    long Id,
    StatusVinculo Status,
    DateTime DataSolicitacao,
    long PassageiroId,
    string PassageiroNome,
    long ResponsavelUsuarioId,
    string ResponsavelNome,
    long MotoristaId,
    string MotoristaNome,
    string CodigoMotorista,
    bool EhTroca);

public sealed record PessoaAdminDto(long UsuarioId, string NomeCompleto, string Email, string? Telefone,
    StatusCadastro StatusCadastro);

public sealed record PassageiroAdminDto(long Id, string NomeCompleto, DateOnly DataNascimento, bool Ativo,
    EnderecoDto? Endereco);

public sealed record MotoristaAdminDto(long MotoristaId, PessoaAdminDto Usuario, string CodigoMotorista,
    VeiculoResumoDto? Veiculo, int VinculosAtivos, int Capacidade);

public sealed record VinculoAtualDto(long Id, long MotoristaId, string MotoristaNome, string CodigoMotorista,
    DateTime? DataAprovacao);

/// <summary>Detalhe com os dados necessários à decisão (spec 11, Angular).</summary>
public sealed record VinculoDetalheAdminDto(
    long Id,
    StatusVinculo Status,
    DateTime DataSolicitacao,
    PassageiroAdminDto Passageiro,
    PessoaAdminDto Responsavel,
    MotoristaAdminDto Motorista,
    VinculoAtualDto? VinculoAtualDoPassageiro,
    bool EhTroca,
    DateTime? DataAprovacao,
    long? AprovadoPorUsuarioId,
    long? VinculoSubstituidoId,
    DateTime? DataRejeicao,
    long? RejeitadoPorUsuarioId,
    string? MotivoRejeicao,
    DateTime? DataCancelamento,
    DateTime? DataEncerramento,
    long? EncerradoPorUsuarioId,
    string? MotivoEncerramento);

public sealed record DecisaoVinculoRequest(string? Motivo);
