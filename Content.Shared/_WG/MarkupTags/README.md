# MarkupTags

Tidies the tags in text that players typed and the game shows as markup, such as paper, news articles, character
descriptions and examine text.

`WGMarkupTags.DropStrayClosings` returns a message without the closing tags that close nothing. A closing tag needs an
opening tag of the same name before it. `[head]` only counts as one with a level, as in `[head=2]`. Text, order and all
other tags stay, and a message with nothing to drop is returned as it is.

- Call it on the finished message, right before it goes to a label. Text put together from pieces is only balanced as a
  whole, and text cut into pieces has to be tidied piece by piece.
- `SetMarkup` and `SetMarkupPermissive` (`RichTextLabelExt`) and the examine tooltip do it already.
- For a name or a title that should show as typed, use `FormattedMessage.EscapeText` when it goes into the markup. A hand
  label's text (`LabelComponent.CurrentLabel`) is escaped when it is written, so don't escape it again.
