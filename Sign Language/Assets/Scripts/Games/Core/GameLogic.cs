using System;
using System.Collections.Generic;

namespace SawtakBeidak.Games
{
    public sealed class ChoiceQuestion<T>
    {
        public T Target { get; }
        public IReadOnlyList<T> Options { get; }
        public int CorrectIndex { get; }

        public ChoiceQuestion(T target, List<T> options)
        {
            Target = target;
            Options = options;
            CorrectIndex = options.IndexOf(target);
        }
    }

    public static class ChoiceQuestions
    {
        public static List<ChoiceQuestion<T>> Build<T>(IList<T> pool, int optionCount, int maxQuestions, Random random,
            Func<T, T, bool> sameAnswer)
        {
            var questions = new List<ChoiceQuestion<T>>();
            if (pool == null || pool.Count < optionCount) return questions;

            var targets = new List<T>(pool);
            MissingLetterQuestion.Shuffle(targets, random);
            foreach (var target in targets)
            {
                if (questions.Count >= maxQuestions) break;
                var others = new List<T>(pool);
                MissingLetterQuestion.Shuffle(others, random);
                var options = new List<T> { target };
                foreach (var item in others)
                {
                    if (options.Count >= optionCount) break;
                    bool duplicate = false;
                    foreach (var chosen in options)
                        if (sameAnswer(chosen, item)) { duplicate = true; break; }
                    if (!duplicate) options.Add(item);
                }
                if (options.Count < optionCount) continue;
                MissingLetterQuestion.Shuffle(options, random);
                questions.Add(new ChoiceQuestion<T>(target, options));
            }
            return questions;
        }
    }

    public sealed class MatchBoard
    {
        public IReadOnlyList<int> Left { get; }
        public IReadOnlyList<int> Right { get; }
        public int PairCount { get; }
        public int Matched { get; private set; }
        public bool IsComplete => Matched == PairCount;

        private readonly bool[] matched;

        public MatchBoard(int pairCount, Random random)
        {
            PairCount = pairCount;
            matched = new bool[pairCount];
            var left = new List<int>();
            var right = new List<int>();
            for (int i = 0; i < pairCount; i++) { left.Add(i); right.Add(i); }
            MissingLetterQuestion.Shuffle(left, random);
            MissingLetterQuestion.Shuffle(right, random);
            Left = left;
            Right = right;
        }

        public bool IsMatched(int pairId) => matched[pairId];

        public bool TryMatch(int leftPairId, int rightPairId)
        {
            if (leftPairId != rightPairId || matched[leftPairId]) return false;
            matched[leftPairId] = true;
            Matched++;
            return true;
        }
    }

    public sealed class MemoryBoard
    {
        public readonly struct Card
        {
            public readonly int PairId;
            public readonly bool IsSign;
            public Card(int pairId, bool isSign) { PairId = pairId; IsSign = isSign; }
        }

        public enum FlipResult { Ignored, FirstCard, Match, NoMatch }

        public IReadOnlyList<Card> Cards { get; }
        public int Attempts { get; private set; }
        public int MatchedPairs { get; private set; }
        public int PairCount { get; }
        public bool IsComplete => MatchedPairs == PairCount;
        public int? FirstSelected { get; private set; }

        private readonly bool[] faceUp;

        public MemoryBoard(int pairCount, Random random)
        {
            PairCount = pairCount;
            var cards = new List<Card>();
            for (int i = 0; i < pairCount; i++) { cards.Add(new Card(i, true)); cards.Add(new Card(i, false)); }
            MissingLetterQuestion.Shuffle(cards, random);
            Cards = cards;
            faceUp = new bool[cards.Count];
        }

        public bool IsFaceUp(int index) => faceUp[index];

        public FlipResult Flip(int index)
        {
            if (index < 0 || index >= Cards.Count || faceUp[index] || pendingHide.HasValue) return FlipResult.Ignored;
            faceUp[index] = true;
            if (FirstSelected == null)
            {
                FirstSelected = index;
                return FlipResult.FirstCard;
            }

            int first = FirstSelected.Value;
            FirstSelected = null;
            Attempts++;
            if (Cards[first].PairId == Cards[index].PairId)
            {
                MatchedPairs++;
                return FlipResult.Match;
            }
            pendingHide = (first, index);
            return FlipResult.NoMatch;
        }

        private (int, int)? pendingHide;
        public bool WaitingToHide => pendingHide.HasValue;

        public (int, int)? HideUnmatched()
        {
            var pair = pendingHide;
            if (pair.HasValue)
            {
                faceUp[pair.Value.Item1] = false;
                faceUp[pair.Value.Item2] = false;
            }
            pendingHide = null;
            return pair;
        }
    }

    public sealed class CountdownTimer
    {
        public float Duration { get; }
        public float Remaining { get; private set; }
        public bool IsFinished => Remaining <= 0f;
        public float Fraction => Duration <= 0 ? 0 : Remaining / Duration;

        public CountdownTimer(float seconds)
        {
            Duration = Math.Max(0f, seconds);
            Remaining = Duration;
        }

        public bool Tick(float deltaSeconds)
        {
            if (IsFinished) return false;
            Remaining = Math.Max(0f, Remaining - Math.Max(0f, deltaSeconds));
            return IsFinished;
        }
    }
}
