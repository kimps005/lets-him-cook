import unittest

from convert_to_lerobot_FSM import (
    AAA_ANNOTATION_SOURCE,
    AAA_INSTRUCTION_TEMPLATE_VERSION,
    compose_training_task,
    prepare_fsm_steps,
    validate_fsm_episode,
)


class ConvertToLerobotFSMTests(unittest.TestCase):
    def setUp(self):
        self.manifest = {
            "taskType": "serve",
            "normalizedInstruction": "acquire serving tray",
            "instructionTemplateVersion": AAA_INSTRUCTION_TEMPLATE_VERSION,
            "success": True,
        }

    def make_step(self, frame_index, stage):
        return {
            "frameIndex": frame_index,
            "taskStage": stage,
            "vlmResult": "",
            "annotationSource": AAA_ANNOTATION_SOURCE,
            "hasAction": True,
        }

    def test_aaa_three_stages_are_preserved_and_use_final_tasks(self):
        steps = [
            self.make_step(0, "LOOK_AT_ORDER_MONITOR"),
            self.make_step(1, "LOOK_AT_SERVING_TRAY"),
            self.make_step(2, "PICKUP_SERVING_TRAY"),
        ]

        prepared = prepare_fsm_steps(
            self.manifest, steps, [], serve_pixel=True
        )

        self.assertEqual(
            [step["taskStage"] for step in prepared],
            [
                "LOOK_AT_ORDER_MONITOR",
                "LOOK_AT_SERVING_TRAY",
                "PICKUP_SERVING_TRAY",
            ],
        )
        self.assertEqual(
            [compose_training_task(self.manifest, step) for step in prepared],
            [
                "look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR",
                "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY",
                "acquire serving tray TASK_STAGE=PICKUP_SERVING_TRAY",
            ],
        )
        self.assertEqual(
            validate_fsm_episode(self.manifest, prepared),
            {
                "LOOK_AT_ORDER_MONITOR": 1,
                "LOOK_AT_SERVING_TRAY": 1,
                "PICKUP_SERVING_TRAY": 1,
            },
        )
        self.assertIsNot(prepared, steps)

    def test_aaa_stage_order_mismatch_is_rejected(self):
        steps = [
            self.make_step(0, "LOOK_AT_SERVING_TRAY"),
            self.make_step(1, "LOOK_AT_ORDER_MONITOR"),
            self.make_step(2, "PICKUP_SERVING_TRAY"),
        ]

        with self.assertRaisesRegex(ValueError, "단계 순서"):
            prepare_fsm_steps(self.manifest, steps, [], serve_pixel=True)

    def test_aaa_vlm_result_is_rejected(self):
        steps = [
            self.make_step(0, "LOOK_AT_ORDER_MONITOR"),
            self.make_step(1, "LOOK_AT_SERVING_TRAY"),
            self.make_step(2, "PICKUP_SERVING_TRAY"),
        ]
        steps[0]["vlmResult"] = "TARGET_CONFIRMED"

        with self.assertRaisesRegex(ValueError, "VLM_RESULT"):
            prepare_fsm_steps(self.manifest, steps, [], serve_pixel=True)


if __name__ == "__main__":
    unittest.main()
