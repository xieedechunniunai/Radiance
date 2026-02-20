using System;
using HutongGames.PlayMaker;

namespace Satchel.Futils;

/// <summary>
/// Satchel-compatible custom FSM action that executes a delegate on enter.
/// </summary>
public class CustomFsmAction : FsmStateAction
{
    public Action? method;

    public CustomFsmAction()
    {
    }

    public CustomFsmAction(Action method)
    {
        this.method = method;
    }

    public override void Reset()
    {
        method = null;
        base.Reset();
    }

    public override void OnEnter()
    {
        method?.Invoke();
        Finish();
    }
}
