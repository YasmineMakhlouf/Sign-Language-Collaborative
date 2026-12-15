using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Games
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Games/Arabic Word Library", fileName = "ArabicWords")]
    public class ArabicWordLibrary : ScriptableObject
    {
        public List<ArabicWordEntry> words = new List<ArabicWordEntry>();
    }
}
