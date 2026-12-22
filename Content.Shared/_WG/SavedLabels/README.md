# Saved labels

A hand labeler keeps up to ten labels. Its window has a **Save label** button for the label it is set to and lists the
saved ones: pressing one sets the labeler to it, and the cross beside it removes it. The labels stay on the labeler, so
they go with it from hand to hand and into a safety deposit box.

Entry points: `WGSavedLabelsComponent` on the `HandLabeler` prototype and `WGSavedLabelsSystem`. Loading a label sends
the labeler's own label message, so the length limit and the checks on written text apply as they do to typing.
