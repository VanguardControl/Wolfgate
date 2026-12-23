# LanguageLessons

One player teaches another to understand a language for the rest of the round. The pupil never learns to speak it.

- One of the two asks and the other agrees through an alert (`PlayerAsk`). The lesson is a do-after on the pupil: both
  stand still, within reach of each other, and stay awake.
- After enough lessons, with a wait between them, the pupil understands the language. The count is on the pupil's mind
  (`WGLessonRecordComponent`), so it survives a new body. The first finished lesson fixes the pupil's language for the
  round.
- Every limit is in `WGLessonRules`: number, length and spacing of lessons, distance, whether the teacher has to be
  born to the language, and whether only languages sold as a trait can be taught.

`WGLanguageLearnerComponent` lets its owner ask anyone for lessons, and adds the verb. Humans have it. A component that
lets its owner offer lessons to anyone would hold its own `WGLessonRules` and call
`WGLanguageLessonSystem.TryRequest` with the teacher as the asker; the rest already works from that side.
