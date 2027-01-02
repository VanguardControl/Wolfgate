wg-asf-archive-title = ASF Archive
wg-asf-archive-verb = Open Records

# Reading
wg-asf-archive-tab-reports = Reports
wg-asf-archive-search = Title, text or author
wg-asf-archive-find = Search
wg-asf-archive-lore = Lore Book
wg-asf-archive-by = { $author }, round { $round }
wg-asf-archive-page = { $page } of { $pages }
wg-asf-archive-newer = Newer
wg-asf-archive-older = Older
wg-asf-archive-loading = The records are being fetched.
wg-asf-archive-none = Nothing has been kept yet.
wg-asf-archive-not-found = No report matches.

# Reports that wait
wg-asf-archive-tab-waiting = Waiting
wg-asf-archive-tab-waiting-count = Waiting ({ $count })
wg-asf-archive-waiting-member = Accept what is worth keeping. A report nobody accepts is gone when the round ends.
wg-asf-archive-waiting-other = Your report waits here until an ASF member accepts it. If nobody does, it is gone when the round ends.
wg-asf-archive-own-waits = Another ASF member has to accept this one.
wg-asf-archive-accept = Accept
wg-asf-archive-turn-down = Turn Down
wg-asf-archive-turn-down-warning = This report is thrown away. Its author can file another.

# Filing
wg-asf-archive-tab-file = File a Report
wg-asf-archive-form-tip = One report a round. Every later round can read it once an ASF member accepts it.
wg-asf-archive-form-done = You have filed your report for this round.
wg-asf-archive-form-title = Title
wg-asf-archive-form-text = What did you find, and what should the next crew know?
wg-asf-archive-form-count = { $count } / { $max }
wg-asf-archive-form-file = File Report

# Popups
wg-asf-archive-filed-now = Your report is filed. It waits for an ASF member to accept it.
wg-asf-archive-filed = You have already filed a report this round.
wg-asf-archive-empty = A report needs a title and some text.
wg-asf-archive-too-long = That is too long for the archive.
wg-asf-archive-members = Only ASF members accept reports.
wg-asf-archive-own = Somebody else has to accept your report.
wg-asf-archive-failed = The archive did not take it. Try again.

# Staff commands
cmd-asfarchive-desc = Prints every report a player filed for the ASF archive. One that still waits has a number below zero.
cmd-asfarchive-help = Usage: asfarchive <username or user ID>
cmd-asfarchive-hint-player = <player>
cmd-asfarchive-unknown = There is no player { $player }.
cmd-asfarchive-header = Archive reports of { $player }: { $count }
cmd-asfarchive-report = #{ $id } | { $character } | round { $round } | { $time } | { $title } | { $text }
cmd-asfarchive-failed = The database could not be reached. See the server log.
cmd-asfarchiveremove-desc = Deletes one report from the ASF archive, or one that still waits.
cmd-asfarchiveremove-help = Usage: asfarchiveremove <report number>. The asfarchive command and the admin log give the number.
cmd-asfarchiveremove-done = Report { $id } is deleted.
cmd-asfarchiveremove-unknown = There is no report { $id }.
