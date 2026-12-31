import io
import json
import unittest

from estimate import FIELDS, estimate, read_votes, render, score


class EstimateTests(unittest.TestCase):
    def test_rounding_and_range(self):
        self.assertEqual(score([1] * 6), 100)
        self.assertEqual(score([3, 4, 2, 3, 3, 3]), 31.3)
        self.assertEqual(score([5, 5, 2, 5, 5, 5]), -16.3)

    def test_median_before_scoring_and_range_includes_center(self):
        votes = []
        for axis in "LMPAD":
            row = dict.fromkeys(FIELDS, 1)
            row[axis] = 2
            row.update(lowM=2, highL=2, fun=4)
            votes.append(row)
        result = estimate(votes)
        rooms = result["ratings"]
        self.assertEqual(result["fun"], 4)
        self.assertEqual(rooms["7"], dict(axes=[1] * 6, score=100, min=87.5, max=100, team=100))
        self.assertEqual((rooms["3"]["score"], rooms["3"]["team"]), (90, 87.5))
        self.assertEqual((rooms["15"]["score"], rooms["15"]["team"]), (87.5, 90))

    def test_invalid_vote(self):
        header = "reviewer,id," + ",".join(FIELDS) + "\n"
        rows = [r + ",role" + ",1" * len(FIELDS) + "\n" for r in "abcde"]
        valid = header + "".join(rows)
        self.assertEqual(len(read_votes(io.StringIO(valid), ["role"])["role"]), 5)
        for bad in (valid + rows[0], valid.replace(rows[0], ""), valid.replace(",1", ",0", 1)):
            with self.assertRaises(ValueError):
                read_votes(io.StringIO(bad), ["role"])

    def test_embedded_json(self):
        data = {"why": "</script>开笼"}
        payload = render("__RATINGS__", data)
        self.assertNotIn("<", payload)
        self.assertEqual(json.loads(payload), data)
        with self.assertRaises(ValueError):
            render("__RATINGS__ __RATINGS__", data)


if __name__ == "__main__":
    unittest.main()
