import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from validate_aaa_core_stage_collection import (
    expected_cyclic_order_distribution,
    validate_episode,
)


class ValidateAAACoreStageCollectionTests(unittest.TestCase):
    def build_episode(
        self,
        root: Path,
        dropped_ticks: int = 0,
        order_number: int = 1,
    ) -> Path:
        episode = root / "episode_test_001"
        episode.mkdir()
        stages = (
            ["LOOK_AT_ORDER_MONITOR"] * 7
            + ["LOOK_AT_SERVING_TRAY"] * 9
            + ["PICKUP_SERVING_TRAY"] * 3
        )
        steps = []
        for index, stage in enumerate(stages):
            pitch = 1.0 if stage == "LOOK_AT_ORDER_MONITOR" else -1.0
            interact = 0.0
            if stage == "PICKUP_SERVING_TRAY":
                pitch = 0.0
                interact = 1.0 if index == len(stages) - 1 else 0.0
            steps.append(
                {
                    "frameIndex": index,
                    "hasAction": True,
                    "isTerminalObservation": False,
                    "normalizedInstruction": "acquire serving tray",
                    "taskStage": stage,
                    "vlmResult": "",
                    "annotationSource": "unity_oracle_core_stage_expert",
                    "action": {
                        "forward": 0.0,
                        "strafe": 0.0,
                        "yaw": 0.0,
                        "pitch": pitch,
                        "interact": interact,
                    },
                    "observation": {"handOccupied": 0.0},
                }
            )
        steps.append(
            {
                "frameIndex": len(stages),
                "hasAction": False,
                "isTerminalObservation": True,
                "observation": {"handOccupied": 1.0},
            }
        )

        steps_path = episode / "steps.jsonl"
        steps_path.write_text(
            "".join(json.dumps(step) + "\n" for step in steps),
            encoding="utf-8",
        )
        payload = steps_path.read_bytes()
        manifest = {
            "schemaVersion": 3,
            "taskType": "serve",
            "normalizedInstruction": "acquire serving tray",
            "instructionTemplateVersion": "aaa_core_stage_pixel_en_v1",
            "success": True,
            "validForBc": True,
            "isComplete": True,
            "integrity": {"isValid": True},
            "droppedFrameCount": 0,
            "droppedTickCount": dropped_ticks,
            "cameraStableId": "teleop_first_person_camera",
            "stepCount": len(steps),
            "actionCount": len(stages),
            "orderNumber": str(order_number),
            "files": [
                {
                    "relativePath": "steps.jsonl",
                    "byteLength": len(payload),
                    "sha256": hashlib.sha256(payload).hexdigest(),
                }
            ],
        }
        (episode / "manifest.json").write_text(
            json.dumps(manifest), encoding="utf-8"
        )
        return episode

    def test_clean_episode_passes(self):
        with tempfile.TemporaryDirectory() as directory:
            result = validate_episode(self.build_episode(Path(directory)))

        self.assertTrue(result.is_valid, result.errors)

    def test_dropped_tick_episode_is_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            result = validate_episode(
                self.build_episode(Path(directory), dropped_ticks=2)
            )

        self.assertFalse(result.is_valid)
        self.assertIn("droppedTickCount가 0이 아닙니다.", result.errors)

    def test_255_episode_distribution_matches_15_number_cycle(self):
        self.assertEqual(
            expected_cyclic_order_distribution(255),
            {order: 17 for order in range(1, 16)},
        )


if __name__ == "__main__":
    unittest.main()
