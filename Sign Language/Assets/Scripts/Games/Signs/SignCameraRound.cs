using System;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Quiz;
using SawtakBeidak.Learning.Recognition;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public sealed class SignCameraRound : IDisposable
    {
        public enum Outcome { None, Accepted, WrongReading, Failed }

        private readonly DeviceCameraController camera;
        private SignRecognitionSession recognition;
        private CameraQuestionTimer timer;
        private float lastStepTime = -1f;
        private int framesSinceBegin;

        public SignCameraRound(DeviceCameraController camera) => this.camera = camera;

        public string Target { get; private set; }
        public string ModelKey { get; private set; }
        public SignRecognitionSession Recognition => recognition;
        public CameraQuestionTimer Timer => timer;
        public SignRecognitionResult LastResult => recognition != null ? recognition.LastResult : SignRecognitionResult.Collecting;
        public bool RecognizerReady => recognition != null && recognition.IsReady && recognition.ModelKey == ModelKey;
        public bool CameraRunning => camera != null && camera.State == DeviceCameraState.Running;
        public bool Ready => RecognizerReady && CameraRunning && framesSinceBegin > 0;
        public string Problem => recognition?.Problem ?? RecognitionDiagnostics.UnavailableMessage;
        public string ModelVersion => recognition?.Model?.Version;

        public bool Begin(string target, string modelKey, int maxAttempts = 0)
        {
            Target = target;
            ModelKey = modelKey;
            if (recognition == null) recognition = SignRecognitionSession.Create(modelKey);
            else if (recognition.ModelKey != modelKey) recognition.SwitchModel(modelKey);
            recognition?.Reset();
            timer = new CameraQuestionTimer(target, maxAttempts);
            lastStepTime = -1f;
            framesSinceBegin = 0;
            if (camera != null && camera.State != DeviceCameraState.Running) camera.StartCamera();
            return RecognizerReady;
        }

        public Outcome Step()
        {
            if (timer == null || !RecognizerReady || !CameraRunning || !camera.HasNewFrame) return Outcome.None;
            recognition.Step(camera.Frame, camera.FrameInfo);
            float now = Time.unscaledTime;
            float delta = lastStepTime < 0f ? 0f : Mathf.Min(now - lastStepTime, 0.5f);
            lastStepTime = now;
            framesSinceBegin++;
            switch (timer.Update(delta, recognition.LastResult))
            {
                case CameraQuestionTimer.Event.Accepted: return Outcome.Accepted;
                case CameraQuestionTimer.Event.WrongReading: return Outcome.WrongReading;
                case CameraQuestionTimer.Event.Failed: return Outcome.Failed;
                case CameraQuestionTimer.Event.ShowPrompt: timer.KeepTrying(); break;
            }
            return Outcome.None;
        }

        public void Restart()
        {
            recognition?.Reset();
            lastStepTime = -1f;
            framesSinceBegin = 0;
            if (camera != null && camera.State != DeviceCameraState.Running) camera.StartCamera();
        }

        public void End() => timer = null;

        public void Dispose()
        {
            timer = null;
            recognition?.Dispose();
            recognition = null;
        }
    }
}
