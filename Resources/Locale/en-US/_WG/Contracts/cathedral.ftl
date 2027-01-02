# Work on the Monolithian Shard, posted as it begins to toll (WGContractSystem.Cathedral).

## Contracts.

wg-contract-shard-prisoner = Bring { $target } home
wg-contract-shard-prisoner-brief = { $target } was taken on the Monolithian Shard and is locked in the Cells there. Get them out and bring them to any station alive. They'll only listen to your crew.
wg-contract-shard-player-brief = { $target } was taken on the Monolithian Shard and is locked in the Cells there. Get them out and bring them to any station alive. You still get paid if they were let go before you arrived, as long as you bring them in.
wg-contract-shard-dead = Recover the body of { $target }
wg-contract-shard-dead-brief = { $target } died on the Monolithian Shard and was left there. The Stellar Blessing would like to bury them. Find the body and put it in the morgue of any station. If a doctor revives them on the way, bring them in alive.
wg-contract-shard-recorder = Recover the recorder of the { $target }
wg-contract-shard-recorder-brief = The Choir have the { $target }'s flight recorder on a shelf in the crypts, under the great church on the Monolithian Shard. Her owners want it back. Listen for it, it's still playing. Bring it to { $home }.
wg-contract-shard-dissenter = Get { $target } off the Shard
wg-contract-shard-dissenter-brief = { $target } lives on the Monolithian Shard and wants out. They are hiding in the crypts under the great church. Find them and bring them to any station alive.
wg-contract-shard-likeness = Photograph the { $target }
wg-contract-shard-likeness-brief = Nobody has a picture of the { $target }, one of the 6 chapels on the Monolithian Shard. Photograph the altar inside it and bring the print to { $home }.
wg-contract-shard-twice = Photograph the { $target } twice
wg-contract-shard-twice-brief = Photograph the altar of the { $target } on the Monolithian Shard twice, once with your eyes open and once with them shut. Bring both prints to { $home }. Our two surveys don't match and we want to know which one is wrong.
wg-contract-shard-silence = Shut down the { $target }
wg-contract-shard-silence-brief = The Choir use the 6 chapels on the Monolithian Shard, and the { $target } is one of them. Break it or turn its altar. One of your crew has to be there when it happens.
wg-contract-shard-relic = Recover { $target }
wg-contract-shard-relic-brief = There's an object on the Monolithian Shard that our records call { $target }. Bring it to { $home }. It isn't safe to carry, so don't hold on to it for longer than you have to.
wg-contract-shard-procession = Lead { $count } people off the Shard
wg-contract-shard-procession-brief = We're lending you an icon of the Sultan. Light it on the Monolithian Shard and lead { $count } of the people there to any station. Keep weapons out of your hands while you're near it.

## Where it is, and what there is to do.

wg-contract-location-shard = { $up ->
        [true] The Monolithian Shard. It's in the sector now.
       *[false] The Monolithian Shard. It rises when its bells stop.
    }
wg-contract-objective-prisoner = Bring { $target } from the Cells to any station
wg-contract-objective-dead = Bring the body of { $target } to a morgue on any station
wg-contract-objective-dissenter = Bring { $target } from the crypts to any station
wg-contract-objective-likeness = Bring a photograph of the altar of the { $target } to { $home }
wg-contract-objective-likeness-plain = Bring a photograph taken with open eyes
wg-contract-objective-likeness-sung = Bring a photograph taken with shut eyes
wg-contract-objective-silence = Break the { $target }, or turn it
wg-contract-objective-relic = Bring { $target } to { $home }
wg-contract-objective-recorder = Bring the recorder of the { $target } from the crypts to { $home }
wg-contract-objective-procession = Lead people off the Shard to any station: { $done } of { $count }
wg-contract-likeness = It shows the altar of the { $chapel }{ $sung ->
        [true] , with flowers on it and somebody kneeling there.
       *[false] , with nobody near it.
    }

## How it can end.

wg-contract-reason-captive-gone = the person you were sent for is gone.
wg-contract-reason-body-gone = the body was destroyed.
wg-contract-reason-captive-dead = the person you were sent for is dead.
wg-contract-reason-captive-joined = the person you were sent for has joined the Choir.
wg-contract-reason-chapel-done = someone else got to the chapel first.
wg-contract-reason-shard-gone = the Monolithian Shard has gone.

## Those who are waiting.

ent-WGMobShardPrisoner = prisoner
    .desc = They've scratched a tally into the wall.
ent-WGMobShardDissenter = pilgrim
    .desc = Their eyes are open, and they keep looking at you.
