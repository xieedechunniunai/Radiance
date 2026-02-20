using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using Satchel.Futils;

namespace Satchel;

/// <summary>
/// Minimal Satchel-compatible FSM helpers used by ImmortalLight migration.
/// </summary>
public static partial class FsmUtil
{
    public static bool TryGetState(this PlayMakerFSM fsm, string stateName, out FsmState? state)
    {
        state = fsm?.Fsm?.GetState(stateName);
        return state != null;
    }

    public static FsmState GetValidState(this PlayMakerFSM fsm, string stateName)
    {
        if (fsm.TryGetState(stateName, out var state))
        {
            return state!;
        }

        throw new ArgumentException($"FSM \"{fsm?.FsmName}\" does not have state \"{stateName}\"");
    }

    public static FsmTransition? GetTransition(this FsmState state, string onEventName)
    {
        if (state?.Transitions == null)
        {
            return null;
        }

        foreach (var transition in state.Transitions)
        {
            if (transition?.EventName == onEventName)
            {
                return transition;
            }
        }

        return null;
    }

    public static FsmTransition? GetTransition(this PlayMakerFSM fsm, string fromStateName, string onEventName)
    {
        return fsm.GetValidState(fromStateName).GetTransition(onEventName);
    }

    public static void ChangeTransition(this FsmState state, string onEventName, string toStateName)
    {
        var transition = state.GetTransition(onEventName)
            ?? throw new ArgumentException($"State \"{state.Name}\" does not have transition \"{onEventName}\"");

        transition.ToState = toStateName;
        transition.ToFsmState = state.Fsm.GetState(toStateName);
    }

    public static void ChangeTransition(this PlayMakerFSM fsm, string fromStateName, string onEventName, string toStateName)
    {
        fsm.GetValidState(fromStateName).ChangeTransition(onEventName, toStateName);
    }

    public static void RemoveTransition(this FsmState state, string onEventName)
    {
        if (state?.Transitions == null || state.Transitions.Length == 0)
        {
            return;
        }

        state.Transitions = state.Transitions
            .Where(t => t?.EventName != onEventName)
            .ToArray();
    }

    public static void RemoveTransition(this PlayMakerFSM fsm, string fromStateName, string onEventName)
    {
        fsm.GetValidState(fromStateName).RemoveTransition(onEventName);
    }

    public static FsmStateAction GetAction(this FsmState state, int index)
    {
        return state.Actions[index];
    }

    public static FsmStateAction GetAction(this PlayMakerFSM fsm, string stateName, int index)
    {
        return fsm.GetValidState(stateName).GetAction(index);
    }

    public static T? GetAction<T>(this FsmState state, int index) where T : FsmStateAction
    {
        return state.GetAction(index) as T;
    }

    public static T? GetAction<T>(this PlayMakerFSM fsm, string stateName, int index) where T : FsmStateAction
    {
        return fsm.GetAction(stateName, index) as T;
    }

    public static void InsertAction(this FsmState state, FsmStateAction action, int index)
    {
        if (state == null || action == null)
        {
            return;
        }

        var current = state.Actions ?? Array.Empty<FsmStateAction>();
        index = Math.Clamp(index, 0, current.Length);

        var actions = new List<FsmStateAction>(current.Length + 1);
        for (int i = 0; i < current.Length; i++)
        {
            if (i == index)
            {
                actions.Add(action);
            }

            actions.Add(current[i]);
        }

        if (index == current.Length)
        {
            actions.Add(action);
        }

        state.Actions = actions.ToArray();
        action.Init(state);
    }

    public static void InsertAction(this PlayMakerFSM fsm, string stateName, FsmStateAction action, int index)
    {
        fsm.GetValidState(stateName).InsertAction(action, index);
    }

    public static void RemoveAction(this FsmState state, int index)
    {
        if (state?.Actions == null || index < 0 || index >= state.Actions.Length)
        {
            return;
        }

        var actions = state.Actions.ToList();
        actions.RemoveAt(index);
        state.Actions = actions.ToArray();
    }

    public static void RemoveAction(this PlayMakerFSM fsm, string stateName, int index)
    {
        fsm.GetValidState(stateName).RemoveAction(index);
    }

    public static void AddCustomAction(this FsmState state, Action method)
    {
        state.InsertAction(new CustomFsmAction { method = method }, state.Actions?.Length ?? 0);
    }

    public static void AddCustomAction(this PlayMakerFSM fsm, string stateName, Action method)
    {
        fsm.GetValidState(stateName).AddCustomAction(method);
    }

    public static void InsertCustomAction(this FsmState state, Action method, int index)
    {
        state.InsertAction(new CustomFsmAction { method = method }, index);
    }

    public static void InsertCustomAction(this PlayMakerFSM fsm, string stateName, Action method, int index)
    {
        fsm.GetValidState(stateName).InsertCustomAction(method, index);
    }

    public static void InsertCustomAction(this FsmState state, Action<FsmState> method, int index)
    {
        state.InsertAction(new CustomFsmAction { method = () => method(state) }, index);
    }

    public static void InsertCustomAction(this PlayMakerFSM fsm, string stateName, Action<PlayMakerFSM> method, int index)
    {
        fsm.GetValidState(stateName).InsertCustomAction(() => method(fsm), index);
    }
}
