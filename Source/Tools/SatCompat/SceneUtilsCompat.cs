using UnityEngine.SceneManagement;

namespace Satchel;

/// <summary>
/// Minimal Satchel-compatible scene helper.
/// </summary>
public static class SceneUtils
{
    public static Scene getCurrentScene()
    {
        return SceneManager.GetActiveScene();
    }
}
