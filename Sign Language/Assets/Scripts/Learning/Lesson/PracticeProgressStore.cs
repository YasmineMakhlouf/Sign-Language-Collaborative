using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Learning.Lessons
{
    public static class PracticeProgressStore
    {
        private const string Prefix = "sawtak.practice.";

        [Serializable]
        private class Item
        {
            public string exercise_id;
            public string model_key;
            public string model_version;
            public string label;
            public float confidence;
        }

        [Serializable]
        private class Saved
        {
            public List<Item> items = new List<Item>();
        }

        private static string Key(string userId, string lessonId) => Prefix + userId + "." + lessonId;

        public static List<ExerciseAnswer> Load(string userId, string lessonId)
        {
            var result = new List<ExerciseAnswer>();
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(lessonId)) return result;
            string json = PlayerPrefs.GetString(Key(userId, lessonId), string.Empty);
            if (string.IsNullOrEmpty(json)) return result;
            try
            {
                var saved = JsonUtility.FromJson<Saved>(json);
                if (saved?.items == null) return result;
                foreach (var item in saved.items)
                    if (item != null && !string.IsNullOrEmpty(item.exercise_id) && !string.IsNullOrEmpty(item.label))
                        result.Add(ExerciseAnswer.CameraRecognized(item.exercise_id, item.model_key, item.model_version, item.label, item.confidence));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Lesson] Saved practice progress couldn't be read: " + e.Message);
            }
            return result;
        }

        public static void Save(string userId, string lessonId, IEnumerable<ExerciseAnswer> answers)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(lessonId)) return;
            var saved = new Saved();
            foreach (var a in answers)
                if (a != null && a.IsCamera && !a.CameraSkipped)
                    saved.items.Add(new Item { exercise_id = a.ExerciseId, model_key = a.ModelKey, model_version = a.ModelVersion,
                                               label = a.RecognizedLabel, confidence = a.Confidence });
            PlayerPrefs.SetString(Key(userId, lessonId), JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
        }

        public static void Clear(string userId, string lessonId)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(lessonId)) return;
            PlayerPrefs.DeleteKey(Key(userId, lessonId));
            PlayerPrefs.Save();
        }
    }
}
