using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Singleton;
using Bomberman.Server.src.Services;

namespace Server.src.Patterns.Mediator;

// IGameMediator already exists in your project:
//   void Notify(object sender, string eventName, object data);

public record PlayerHit(string PlayerId, int Health);
public record EnemyHit(object EnemyId, int Health);

public class GameMediator : IGameMediator
{
    private readonly IPlayerService _playerService;
    private readonly EnemyService _enemyService;
    private readonly GameManager _gameManager = GameManager.Instance;

    public GameMediator(IPlayerService playerService, EnemyService enemyService)
    {
        _playerService = playerService;
        _enemyService = enemyService;
    }

    public void Notify(object sender, string eventName, object data)
    {
        if (eventName == "BombExploded")
            HandleBombExploded((ExplosionData)data);
    }

    private void HandleBombExploded(ExplosionData e)
    {
        // 1. players
        foreach (var player in _playerService.GetAllPositions())
        {
            if (!_gameManager.CanPlay(player.Key)) continue;

            int health = _playerService.ApplyExplosionDamage(player.Key, e.X, e.Y, e.Radius);
            e.PlayerHits.Add(new PlayerHit(player.Key, health));
            if (health == 0 && player.Key != e.OwnerId)
                e.OpponentsDefeated++;
        }

        // 2. enemies
        _enemyService.DamageInRadius(e);

        // 3. blocks
        e.BlocksDestroyed = _gameManager.DestroyBlocksInBlast(e.X, e.Y, e.Radius).Count;
    }
}