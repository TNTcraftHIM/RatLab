using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace RatLab.Advanced;

/// <summary>逐项归还同一轮持有的资源。独立的回收有机会完成，调用者仍能看到原始异常。</summary>
internal sealed class Cleanup
{
    private readonly Func<bool> _current;
    private List<Exception> _errors;

    internal Cleanup(Func<bool> current = null) => _current = current;

    internal void Run(Action release)
    {
        if (_current != null && !_current())
            return;
        try
        {
            release();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            (_errors ??= new List<Exception>()).Add(error);
        }
    }

    internal void Finish()
    {
        if (_errors == null)
            return;
        if (_errors.Count == 1)
            ExceptionDispatchInfo.Capture(_errors[0]).Throw();
        throw new AggregateException(_errors);
    }
}
