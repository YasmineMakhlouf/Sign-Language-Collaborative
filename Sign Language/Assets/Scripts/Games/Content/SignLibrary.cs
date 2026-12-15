using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Games
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Games/Sign Library", fileName = "SignLibrary")]
    public class SignLibrary : ScriptableObject
    {
        public List<SignItem> signs = new List<SignItem>();
    }
}
