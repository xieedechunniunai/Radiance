using System;
using System.Collections.Generic;
using HutongGames.PlayMaker;

namespace Satchel.Futils;

/// <summary>
/// Minimal Satchel-compatible FSM variable helpers used by ImmortalLight migration.
/// </summary>
public static class FsmVariables
{
    public static NamedVariable[]? GetVariables<T>(this PlayMakerFSM fsm) where T : NamedVariable, new()
    {
        if (fsm == null)
        {
            return null;
        }

        var variables = fsm.FsmVariables;
        var type = typeof(T);
        if (type == typeof(FsmFloat))
        {
            return variables.FloatVariables;
        }

        if (type == typeof(FsmInt))
        {
            return variables.IntVariables;
        }

        if (type == typeof(FsmBool))
        {
            return variables.BoolVariables;
        }

        if (type == typeof(FsmString))
        {
            return variables.StringVariables;
        }

        if (type == typeof(FsmVector2))
        {
            return variables.Vector2Variables;
        }

        if (type == typeof(FsmVector3))
        {
            return variables.Vector3Variables;
        }

        if (type == typeof(FsmColor))
        {
            return variables.ColorVariables;
        }

        if (type == typeof(FsmRect))
        {
            return variables.RectVariables;
        }

        if (type == typeof(FsmQuaternion))
        {
            return variables.QuaternionVariables;
        }

        if (type == typeof(FsmGameObject))
        {
            return variables.GameObjectVariables;
        }

        if (type == typeof(FsmObject))
        {
            return variables.ObjectVariables;
        }

        return null;
    }

    public static void SetVariables<T>(this PlayMakerFSM fsm, NamedVariable[] namedVariables) where T : NamedVariable, new()
    {
        if (fsm == null || namedVariables == null)
        {
            return;
        }

        var variables = fsm.FsmVariables;
        var type = typeof(T);
        if (type == typeof(FsmFloat))
        {
            variables.FloatVariables = Array.ConvertAll(namedVariables, v => (FsmFloat)v);
        }
        else if (type == typeof(FsmInt))
        {
            variables.IntVariables = Array.ConvertAll(namedVariables, v => (FsmInt)v);
        }
        else if (type == typeof(FsmBool))
        {
            variables.BoolVariables = Array.ConvertAll(namedVariables, v => (FsmBool)v);
        }
        else if (type == typeof(FsmString))
        {
            variables.StringVariables = Array.ConvertAll(namedVariables, v => (FsmString)v);
        }
        else if (type == typeof(FsmVector2))
        {
            variables.Vector2Variables = Array.ConvertAll(namedVariables, v => (FsmVector2)v);
        }
        else if (type == typeof(FsmVector3))
        {
            variables.Vector3Variables = Array.ConvertAll(namedVariables, v => (FsmVector3)v);
        }
        else if (type == typeof(FsmColor))
        {
            variables.ColorVariables = Array.ConvertAll(namedVariables, v => (FsmColor)v);
        }
        else if (type == typeof(FsmRect))
        {
            variables.RectVariables = Array.ConvertAll(namedVariables, v => (FsmRect)v);
        }
        else if (type == typeof(FsmQuaternion))
        {
            variables.QuaternionVariables = Array.ConvertAll(namedVariables, v => (FsmQuaternion)v);
        }
        else if (type == typeof(FsmGameObject))
        {
            variables.GameObjectVariables = Array.ConvertAll(namedVariables, v => (FsmGameObject)v);
        }
        else if (type == typeof(FsmObject))
        {
            variables.ObjectVariables = Array.ConvertAll(namedVariables, v => (FsmObject)v);
        }
    }

    public static void AddVariable<T>(this PlayMakerFSM fsm, string name) where T : NamedVariable, new()
    {
        AddGetVariable<T>(fsm, name);
    }

    public static T? AddGetVariable<T>(this PlayMakerFSM fsm, string name) where T : NamedVariable, new()
    {
        var variables = fsm.GetVariables<T>();
        if (variables == null)
        {
            return null;
        }

        var list = new List<T>(Array.ConvertAll(variables, v => (T)v));
        var newVar = new T { Name = name };
        list.Add(newVar);
        fsm.SetVariables<T>(Array.ConvertAll(list.ToArray(), v => (NamedVariable)v));
        return newVar;
    }

    public static T? GetVariable<T>(this PlayMakerFSM fsm, string name) where T : NamedVariable, new()
    {
        var variables = fsm.GetVariables<T>();
        if (variables == null)
        {
            return null;
        }

        foreach (var variable in variables)
        {
            if (variable is T typed && typed.Name == name)
            {
                return typed;
            }
        }

        return null;
    }
}
