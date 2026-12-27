"""Rat Game 27255890: exact chance of drawing the computer and opening with it.

Assume a normal round, no completed goals, and uniform draws from the remaining
18-goal pool after excluding SetOffTraps. Each row is conditional on cage location.
This models selection only, not whether players work on or finish a goal.
"""
from collections import defaultdict
from fractions import Fraction

PRIORITY = {"pill", "tape"}
COMMON = ({"male", "female", "restroom_sink"}, {"restroom_sink", "kitchen_sink"}, PRIORITY)
EXTRA = {
    "Kitchen": {"pill", "gas", "kitchen_sink"},
    "MainRestaurant": {"phone", "alarm"},
    "StorageRoom": set(),
}


def odds(cage):
    groups = (*COMMON, EXTRA[cage])
    named = frozenset({"computer"}).union(*groups)
    # Remove only groups directly containing the draw. Overlaps are not transitive.
    removes = {g: {g}.union(*(group for group in groups if g in group)) for g in named}
    # Equivalent non-priority, non-exclusive goals need only a count. Rank 0 = absent.
    states = {(named, 18 - len(named), 0): Fraction(1)}
    for draw in range(1, 8):
        after = defaultdict(Fraction)
        for (available, others, rank), probability in states.items():
            share = probability / (len(available) + others)
            if others:
                after[available, others - 1, rank] += share * others
            for goal in available:
                # The stable priority sort moves a later pill or tape ahead of the computer.
                new_rank = draw if goal == "computer" else rank + int(rank > 0 and goal in PRIORITY)
                after[available - removes[goal], others, new_rank] += share
        states = after
        assert sum(states.values()) == 1
        if draw >= 4:  # Custom settings allow 3–6 stars. The game draws one spare goal.
            picked = sum(p for (_, _, rank), p in states.items() if rank)
            opening = sum(p for (_, _, rank), p in states.items() if 1 <= rank <= 2)
            yield draw - 1, picked, opening


if __name__ == "__main__":
    print("cage             stars   in_pool   first_two")
    for location in EXTRA:
        for stars, picked, opening in odds(location):
            print(f"{location:<16} {stars:>5}  {float(picked):>8.4%}  {float(opening):>10.4%}")
