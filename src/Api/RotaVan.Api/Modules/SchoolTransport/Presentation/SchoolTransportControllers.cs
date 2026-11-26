using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.BuildingBlocks.Authentication;

namespace RotaVan.Api.Modules.SchoolTransport.Presentation;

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
