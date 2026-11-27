using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.BuildingBlocks.Authentication;

namespace MoveVan.Api.Modules.SchoolTransport.Presentation;

/// <summary>Adendo 19.1: passageiros do responsável autenticado (identificado pelo JWT).</summary>
[ApiController]
[Route("api/v1/passageiros")]
[Authorize(Policy = Politicas.ResponsavelAprovado)]
public sealed class PassageirosController(IPassageiroService servico) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<PassageiroDto>> Listar([FromQuery] bool incluirInativos, CancellationToken ct) =>
        servico.ListarAsync(incluirInativos, ct);

    [HttpGet("{id:long}")]
    public Task<PassageiroDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    [HttpPost]
    [ProducesResponseType<PassageiroDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PassageiroDto>> Criar(CriarPassageiroRequest request, CancellationToken ct)
    {
        var passageiro = await servico.CriarAsync(request, ct);
        return CreatedAtAction(nameof(Obter), new { id = passageiro.Id }, passageiro);
    }

    [HttpPut("{id:long}")]
    public Task<PassageiroDto> Atualizar(long id, AtualizarPassageiroRequest request, CancellationToken ct) =>
        servico.AtualizarAsync(id, request, ct);

    [HttpPatch("{id:long}/ativar")]
    public Task<PassageiroDto> Ativar(long id, CancellationToken ct) => servico.AtivarAsync(id, ct);

    [HttpPatch("{id:long}/desativar")]
    public Task<PassageiroDto> Desativar(long id, CancellationToken ct) => servico.DesativarAsync(id, ct);
}

/// <summary>Adendo 19.2: endereço e ponto de embarque do passageiro (um por passageiro).</summary>
[ApiController]
[Route("api/v1/passageiros/{passageiroId:long}/endereco")]
[Authorize(Policy = Politicas.ResponsavelAprovado)]
public sealed class EnderecosController(IEnderecoService servico) : ControllerBase
{
    [HttpGet]
    public Task<EnderecoDto> Obter(long passageiroId, CancellationToken ct) => servico.ObterAsync(passageiroId, ct);

    [HttpPost]
    [ProducesResponseType<EnderecoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<EnderecoDto>> Criar(long passageiroId, EnderecoRequest request, CancellationToken ct)
    {
        var endereco = await servico.CriarAsync(passageiroId, request, ct);
        return CreatedAtAction(nameof(Obter), new { passageiroId }, endereco);
    }

    [HttpPut]
    public Task<EnderecoDto> Atualizar(long passageiroId, EnderecoRequest request, CancellationToken ct) =>
        servico.AtualizarAsync(passageiroId, request, ct);
}

/// <summary>Adendo 19.3: vínculos e solicitações dos passageiros do responsável autenticado.</summary>
[ApiController]
[Route("api/v1/vinculos")]
[Authorize(Policy = Politicas.ResponsavelAprovado)]
public sealed class VinculosController(IVinculoService servico) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<VinculoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<VinculoDto>> Solicitar(SolicitarVinculoRequest request, CancellationToken ct)
    {
        var vinculo = await servico.SolicitarAsync(request, ct);
        return CreatedAtAction(nameof(Obter), new { id = vinculo.Id }, vinculo);
    }

    [HttpGet]
    public Task<IReadOnlyList<VinculoDto>> Listar(CancellationToken ct) => servico.ListarAsync(ct);

    [HttpGet("passageiro/{passageiroId:long}")]
    public Task<IReadOnlyList<VinculoDto>> ListarDoPassageiro(long passageiroId, CancellationToken ct) =>
        servico.ListarDoPassageiroAsync(passageiroId, ct);

    [HttpGet("{id:long}")]
    public Task<VinculoDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    [HttpPatch("{id:long}/cancelar")]
    public Task<VinculoDto> Cancelar(long id, CancellationToken ct) => servico.CancelarAsync(id, ct);
}

/// <summary>Adendo 19.4: decisões administrativas sobre vínculos. Administrador vem do JWT.</summary>
[ApiController]
[Route("api/v1/admin/vinculos")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminVinculosController(IAdminVinculoService servico) : ControllerBase
{
    [HttpGet]
    public Task<MoveVan.BuildingBlocks.Common.PaginaResultado<VinculoResumoAdminDto>> Listar(
        [FromQuery] FiltroVinculosAdmin filtro, CancellationToken ct) => servico.ListarAsync(filtro, ct);

    [HttpGet("{id:long}")]
    public Task<VinculoDetalheAdminDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    [HttpPost("{id:long}/aprovar")]
    public Task<VinculoDetalheAdminDto> Aprovar(long id, CancellationToken ct) => servico.AprovarAsync(id, ct);

    [HttpPost("{id:long}/rejeitar")]
    public Task<VinculoDetalheAdminDto> Rejeitar(long id, DecisaoVinculoRequest request, CancellationToken ct) =>
        servico.RejeitarAsync(id, request, ct);

    [HttpPost("{id:long}/encerrar")]
    public Task<VinculoDetalheAdminDto> Encerrar(long id, DecisaoVinculoRequest request, CancellationToken ct) =>
        servico.EncerrarAsync(id, request, ct);
}

/// <summary>RF-12, spec 8 — Acompanhamento: sessões individuais por passageiro do responsável autenticado.</summary>
[ApiController]
[Route("api/v1/acompanhamentos")]
[Authorize(Policy = Politicas.ResponsavelAprovado)]
public sealed class AcompanhamentosController(IAcompanhamentoService servico) : ControllerBase
{
    /// <summary>Inicia "Aguardando motorista" para um passageiro.</summary>
    [HttpPost]
    [ProducesResponseType<AcompanhamentoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AcompanhamentoDto>> Iniciar(IniciarAcompanhamentoRequest request, CancellationToken ct)
    {
        var sessao = await servico.IniciarAsync(request, ct);
        return CreatedAtAction(nameof(Obter), new { id = sessao.Id }, sessao);
    }

    /// <summary>Sessões abertas do responsável (uma por passageiro).</summary>
    [HttpGet]
    public Task<IReadOnlyList<AcompanhamentoDto>> ListarAbertos(CancellationToken ct) => servico.ListarAbertosAsync(ct);

    [HttpGet("{id:long}")]
    public Task<AcompanhamentoDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    [HttpPost("{id:long}/cancelar")]
    public Task<AcompanhamentoDto> Cancelar(long id, CancellationToken ct) => servico.CancelarAsync(id, ct);

    [HttpPost("{id:long}/embarque")]
    public Task<AcompanhamentoDto> Embarque(long id, CancellationToken ct) => servico.RegistrarEmbarqueAsync(id, ct);

    /// <summary>RN-21: resposta "sim, continuar aguardando".</summary>
    [HttpPost("{id:long}/continuar-espera")]
    public Task<AcompanhamentoDto> ContinuarEspera(long id, CancellationToken ct) => servico.ContinuarEsperaAsync(id, ct);
}

/// <summary>RF-08: veículo único do motorista autenticado.</summary>
[ApiController]
[Route("api/v1/motorista/veiculo")]
[Authorize(Policy = Politicas.MotoristaAprovado)]
public sealed class MotoristaVeiculoController(IVeiculoService servico) : ControllerBase
{
    [HttpGet]
    public Task<VeiculoDto> Obter(CancellationToken ct) => servico.ObterAsync(ct);

    /// <summary>Cadastra (201) ou atualiza (200) o veículo.</summary>
    [HttpPut]
    public async Task<ActionResult<VeiculoDto>> Salvar(SalvarVeiculoRequest request, CancellationToken ct)
    {
        var (veiculo, criado) = await servico.SalvarAsync(request, ct);
        return criado ? StatusCode(StatusCodes.Status201Created, veiculo) : Ok(veiculo);
    }
}
