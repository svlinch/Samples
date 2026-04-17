using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using System.Linq;
using System.Threading;

public class BackgroundWriter
{
    [Inject] private readonly IRepositotyService _repository;
    [Inject] private readonly IUserContext _context;

    private bool _isProcessing;

    public void HandleUpdate(float dt)
    {
        if (_isProcessing) return;
        ScanEntities(_context.GlobalCTS).Forget();
    }

    private async UniTask ScanEntities(CancellationToken cts)
    {
        if (_isProcessing) return;
        _isProcessing = true;

        var tasks = new List<UniTask>();
        var sets = _context.GetAll();

        foreach (var set in sets)
        {
            var entities = set.GetAll();
            foreach (var entity in entities)
            {
                var inbox = entity.Inbox;
                if (inbox == null) continue;
                if (!entity.HasChanges || !entity.IsReadyToWrite) continue;

                if (Time.time - inbox.TimeSaved > inbox.SavePeriod)
                {
                    tasks.Add(entity.EnsureSaved(cts));
                }
            }
        }

        try
        {
            if (tasks.Count > 0)
            {
                await UniTask.WhenAll(tasks);
            }
        }
        catch (OperationCanceledException) { Debug.Log("writer cancelled"); }
        finally
        {
            _isProcessing = false;
        }
    }
}
