using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Models;
using Bomberman.Server.src.Patterns.Iterator;
using Bomberman.Server.src.Patterns.Singleton;
using Microsoft.AspNetCore.DataProtection.KeyManagement.Internal;
using Server.src.Patterns.ChainOfResponsibility;

namespace Server.src.Facade;

public class GameFacade
{
    private readonly IPlayerService _playerService;
    private readonly IBombService _bombService;
    private readonly GameManager _gameManager = GameManager.Instance;
    private readonly ILogger<GameFacade> _logger;
    private readonly ActionHandler _bombChain;

    public GameFacade(IPlayerService playerService, IBombService bombService, ILogger<GameFacade> logger)
    {
        _playerService = playerService;
        _bombService = bombService;
        _logger = logger;
        _bombChain = new RoundStateHandler(_gameManager.RoundContext);
        _bombChain.SetNext(new PlayerConnectedHandler(_gameManager))
                  .SetNext(new PlayerAliveHandler(_gameManager))
                  .SetNext(new BombAvailableHandler(_gameManager));
    }

    public PlayerPosition MovePlayer(string id, int x, int y) =>
        _playerService.UpdatePosition(id, x, y);

    public PlayerPosition GetPosition(string id) =>
        _playerService.GetPosition(id);

    public int GetHealth(string id) =>
    _playerService.GetPlayerHealth(id);

    // bombs
    public async Task PlaceBomb(string id)
    {
        if (!_bombChain.Handle(new ActionContext(id))) return;
        try
        {
            await _bombService.TryPlaceBombAsync(id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process bomb for connection {ConnectionId}", id);
        }
    }

    public void CancelBomb(string id) =>
    _bombService.RemovePlayerBomb(id);

    // --- joining and leaving: combines several subsystems ---
    public PlayerPosition JoinPlayer(string id) =>
        _playerService.GetPosition(id);

    public IEnumerable<KeyValuePair<string, PlayerPosition>> GetOtherPlayers(string id)
    {
        IGameIterator<KeyValuePair<string, Player>> iterator =
            _gameManager.CreateConnectedPlayerIterator();
        while (iterator.HasNext())
        {
            var player = iterator.Next();
            if (player.Key != id)
                yield return new KeyValuePair<string, PlayerPosition>(
                    player.Key, _playerService.GetPosition(player.Key));
        }
    }

    public IEnumerable<(string Id, int X, int Y, int Health)> GetEnemies() =>
        _gameManager.GetEnemies().Select(p =>
            (p.Key, p.Value.Position.X, p.Value.Position.Y, p.Value.Health));

    public void LeavePlayer(string id)
    {
        _playerService.RemovePlayer(id);
        _bombService.RemovePlayerBomb(id);
    }
}

