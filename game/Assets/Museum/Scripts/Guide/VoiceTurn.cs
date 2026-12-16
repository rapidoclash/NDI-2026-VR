namespace Museum.Guide
{
    /// <summary>
    /// One push-to-talk turn and its timeouts. In Light the server says nothing when it hears nothing (empty audio, blank
    /// transcript, transcription failure), so a turn with no final transcript ends after <see cref="TranscriptSeconds"/>;
    /// an answer ends after <see cref="AnswerSeconds"/> from the transcript (the server's 90 s turn plus its speech).
    /// Answer events are only taken while answering, so a late <c>done</c> never ends a new press.
    /// </summary>
    public class VoiceTurn
    {
        public const float TranscriptSeconds = 20f, AnswerSeconds = 120f;
        public const string NothingHeard = "Je n'ai rien entendu";

        public VoiceLink.State State { get; private set; } = VoiceLink.State.Idle;

        float since;
        bool heard;

        public bool Press()
        {
            if (State != VoiceLink.State.Idle) return false;
            State = VoiceLink.State.Listening;
            return true;
        }

        public void Release(float now)
        {
            if (State != VoiceLink.State.Listening) return;
            State = VoiceLink.State.Answering;
            since = now;
            heard = false;
        }

        /// <summary>The final transcript arrived: the answer's clock starts.</summary>
        public void Heard(float now)
        {
            heard = true;
            since = now;
        }

        public bool Accepts(string type) => State == VoiceLink.State.Answering &&
            (type == "transcript" || type == "guide_text" || type == "done" || type == "error" || type == "interrupted");

        /// <summary>Ends a turn that waited too long; returns the French line to show, or null.</summary>
        public string Tick(float now)
        {
            if (State != VoiceLink.State.Answering) return null;
            if (!heard && now - since > TranscriptSeconds) { End(); return NothingHeard; }
            if (heard && now - since > AnswerSeconds) { End(); return VoiceMessages.Cut; }
            return null;
        }

        public void End() => State = VoiceLink.State.Idle;
    }
}
