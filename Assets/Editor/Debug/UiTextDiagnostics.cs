using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace TechnicalAssessment.EditorTools
{
    /// <summary>Development aid: logs the render state of every UI TextMeshPro in the open scene.</summary>
    public static class UiTextDiagnostics
    {
        [MenuItem("Tools/Motor Sim/Debug/Log UI Text State")]
        public static void Log()
        {
            var sb = new StringBuilder("[UiTextDiag]\n");
            foreach (TextMeshProUGUI t in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
            {
                Mesh mesh = t.mesh;
                Material mat = t.materialForRendering;
                sb.Append(t.name)
                  .Append(" | active=").Append(t.isActiveAndEnabled)
                  .Append(" | font=").Append(t.font != null ? t.font.name : "NULL")
                  .Append(" | size=").Append(t.fontSize)
                  .Append(" | alpha=").Append(t.color.a.ToString("0.00"))
                  .Append(" | rect=").Append(t.rectTransform.rect.size)
                  .Append(" | verts=").Append(mesh != null ? mesh.vertexCount : -1)
                  .Append(" | shader=").Append(mat != null && mat.shader != null ? mat.shader.name : "NULL")
                  .Append(" | text='").Append(t.text).Append("'\n");
            }
            Debug.Log(sb.ToString());
        }
    }
}
