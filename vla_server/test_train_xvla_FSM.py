import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

import torch

from train_xvla_FSM import FSMTrainingBatchAdapter, legacy


class FSMTrainingBatchAdapterTests(unittest.TestCase):
    def test_collect_pickup_frame_is_relabelled_without_changing_action(self):
        adapter = FSMTrainingBatchAdapter()
        action = torch.zeros((1, 30, 5), dtype=torch.float32)
        action[0, 0, 4] = 1.0
        batch = {
            "task": [
                "collect and return the tray "
                "TASK_STAGE=SEARCH_TRAY_STATION VLM_RESULT=TARGET_UNCLEAR"
            ],
            "observation.state": torch.tensor(
                [[0.0, 0.0, 0.0, 0.0, 0.0]], dtype=torch.float32
            ),
            "action": action.clone(),
        }

        result = adapter(batch)

        self.assertEqual(
            result["task"][0],
            "collect and return the tray "
            "TASK_STAGE=APPROACH_EMPTY_TRAY VLM_RESULT=TARGET_CONFIRMED",
        )
        self.assertTrue(torch.equal(result["action"], action))
        self.assertEqual(adapter.corrected_samples, 1)

    def test_non_pickup_search_frame_is_not_relabelled(self):
        adapter = FSMTrainingBatchAdapter()
        task = (
            "collect and return the tray "
            "TASK_STAGE=SEARCH_TRAY_STATION VLM_RESULT=TARGET_UNCLEAR"
        )
        batch = {
            "task": [task],
            "observation.state": torch.tensor(
                [[0.0, 0.0, 0.0, 1.0, 0.0]], dtype=torch.float32
            ),
            "action": torch.zeros((1, 30, 5), dtype=torch.float32),
        }

        result = adapter(batch)

        self.assertEqual(result["task"][0], task)
        self.assertEqual(adapter.corrected_samples, 0)


class ResumeCheckpointTests(unittest.TestCase):
    def test_latest_complete_checkpoint_is_selected(self):
        with TemporaryDirectory() as temp_dir:
            output_dir = Path(temp_dir)
            for step in (5_000, 10_000):
                checkpoint = output_dir / f"step_{step:06d}"
                checkpoint.mkdir()
                (checkpoint / "model.safetensors").write_bytes(b"model")
                (checkpoint / "train_meta.json").write_text(
                    f'{{"step": {step}}}', encoding="utf-8"
                )

            incomplete = output_dir / "step_015000"
            incomplete.mkdir()
            (incomplete / "train_meta.json").write_text(
                '{"step": 15000}', encoding="utf-8"
            )

            self.assertEqual(
                legacy.find_latest_checkpoint(output_dir, max_step=30_000),
                output_dir / "step_010000",
            )


if __name__ == "__main__":
    unittest.main()
