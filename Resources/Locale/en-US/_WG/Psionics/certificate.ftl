# THE CERTIFICATE. Every word on the card Academy Arxum signs for an Esper, and what the game says about that card.
#
# How to change it:
#   Change what stands to the right of the = sign and save the file. Leave the name on the left alone.
#   With the game open, click back into its window: the new words are on the card at once, even while it lies open.
#   Whatever isn't printed on the card, like the pop-ups, changes when the game is started again.
#   To look at one without earning it, open the console with ~ and type one of these:
#     wg_certificate spark
#     wg_certificate luminary
#     wg_certificate radiant
#     wg_certificate astral
#     wg_certificate luminary withdrawn    after the lab has cut the seal out
#     wg_certificate luminary write        as a Handler with a pen to it
#   None of that signs anything, and nobody else sees it.
#
# Good to know:
#   Words in curly brackets, like { $name }, are filled in by the game. Move them about, or leave them out.
#   Capital letters are capital because they are typed that way here.
#   A line that starts with # is a note to ourselves. The game never shows it.
#   To leave a line empty, write {""} after the = sign.
#   The names of the four certificates are used everywhere: on the card, at Lab Control, by a judge's app and a doctor's
#   scanner. So are the six things the lab can see somebody do.

## 1. The left page, from the top

wg-esper-card-academy = ACADEMY ARXUM

# Which certificate it is, and what it says about its bearer. There is room for two lines of about forty letters under the name.
wg-esper-certificate-spark = Spark
wg-esper-certificate-spark-line = The bearer knows what they are, and can stop.
wg-esper-certificate-luminary = Luminary
wg-esper-certificate-luminary-line = The bearer can be trusted beside other people.
wg-esper-certificate-radiant = Radiant
wg-esper-certificate-radiant-line = The bearer can be sent out alone, and can teach.
wg-esper-certificate-astral = Astral
wg-esper-certificate-astral-line = You'd know.

# The ruled space where a Handler writes something of their own with a pen, four lines of it. What they write isn't in this file.
wg-esper-card-entry = HANDLER'S ENTRY

# Beside the seal. Four lines at the most, each on a line of its own and set in from the edge like these. They run under the
# seal after about twenty-five letters.
wg-esper-card-motto =
    Be still.
    Hold on. Gently.
    Spend what you have.

wg-esper-card-practice = CERTIFICATE OF PRACTICE

## 2. The right page, from the top

wg-esper-card-bearer = THE BEARER
wg-esper-card-species = SPECIES
wg-esper-card-number = NUMBER
# AX is for Arxum. Every Esper on the register has a number of their own.
wg-esper-number = AX { $number }
wg-esper-card-signed = SIGNED

wg-esper-card-seen = SEEN BY THE LAB
wg-esper-proof-reading = A full reading in the chair
wg-esper-proof-stillness = Forty seconds of Stillness
wg-esper-proof-blindplate = The blind plate
wg-esper-proof-controlledcast = A controlled cast
wg-esper-proof-taught = Another Esper brought through
wg-esper-proof-pin = The pin

# Under the Handler's name, or where it would be on an Astral card.
wg-esper-card-examiner = EXAMINER · LANTERN POST
wg-esper-card-unsigned = NOBODY SIGNS FOR THIS ONE

wg-esper-card-press = ARXUM · LP

## 3. The stamp on one that was taken back

wg-esper-card-withdrawn = WITHDRAWN
# The day, the Handler who asked for it back and the Envoy who agreed.
wg-esper-certificate-withdrawn-by = { $day } · { $handler } · Envoy: { $envoy }
# On a card the register has never heard of.
wg-esper-certificate-withdrawn-unknown = Not on the register

## 4. Writing in it

# What the empty space says while a Handler has a pen to it, and the button that ends it.
wg-esper-card-entry-hint = Write here.
wg-esper-card-entry-write = Write it in
# At Lab Control, once a Handler has signed.
wg-esper-certificate-room = There's room on it for a line of your own. Use a pen.
# To somebody whose pen isn't welcome.
wg-esper-certificate-no-handler = This space is for a Handler.
wg-esper-certificate-no-own = Not in your own. Ask another Handler.
wg-esper-certificate-no-seal = The seal is gone. There's nothing left to write in.

## 5. The card in somebody's hand

ent-WGEsperCertificate = certificate of practice
    .desc = Issued by Academy Arxum to an Esper somebody was willing to sign for.
wg-esper-certificate-item = certificate of practice ({ $name })
wg-esper-certificate-examine = { $name }. { $certificate }.
wg-esper-certificate-examine-withdrawn = { $name }. The seal has been cut out.
wg-esper-card-close = Close

## 6. What its bearer hears

wg-esper-certificate-signed = { $handler } signs for you. { $certificate }.
wg-esper-certificate-lost = Your certificate was withdrawn on { $day }. The trials are still there, and so are the Handlers.
# The card, laid on Lab Control.
wg-esper-card-stands = The register agrees.
wg-esper-card-cut = The register doesn't agree. The desk cuts the seal out.

## 7. On the register, for somebody who has none

wg-esper-certificate-none = No certificate
