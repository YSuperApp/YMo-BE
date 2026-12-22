"""Local-only YuNet + SFace verification with MiniFASNet presentation-attack checks."""
import hashlib
import json
import os
from pathlib import Path
import time

os.environ.setdefault("OPENCV_IO_MAX_IMAGE_PIXELS", "16000000")
import cv2
import numpy as np

class VerificationError(Exception):
    def __init__(self, code):
        self.code = code
        super().__init__(code)

def check_motion(areas, motion):
    if len(areas) < 12 or motion not in ("steady", "closer", "farther"):
        return False
    values = np.asarray(areas, dtype=np.float64)
    if not np.isfinite(values).all() or np.any(values <= 0):
        return False
    if motion == "steady":
        return True
    third = len(values) // 3
    start, middle, end = (float(np.median(part)) for part in (values[:third], values[third:2*third], values[2*third:]))
    changed = middle / start >= 1.35 if motion == "closer" else middle / start <= 0.70
    return bool(changed and 0.80 <= end / start <= 1.25)

def evaluate_scores(similarities, pad_scores, areas, motion, match_threshold, pad_threshold):
    similarity = np.asarray(similarities)
    pad = np.asarray(pad_scores)
    if len(similarity) < 12 or len(pad) != len(similarity) or not np.isfinite(similarity).all() or not np.isfinite(pad).all():
        raise VerificationError("FACE_QUALITY_INVALID")
    if float(np.median(similarity)) < match_threshold or float(np.mean(similarity >= match_threshold - 0.05)) < 0.80:
        raise VerificationError("FACE_NO_MATCH")
    if float(np.mean(pad)) < pad_threshold or float(np.min(pad)) < 0.50:
        raise VerificationError("FACE_SPOOF_DETECTED")
    if not check_motion(areas, motion):
        raise VerificationError("FACE_MOTION_REQUIRED")
    return float(np.median(similarity)), float(np.mean(pad))

class FaceEngine:
    def __init__(self, directory):
        directory = Path(directory)
        manifest = json.loads((Path(__file__).parent / "models-manifest.json").read_text(encoding="utf-8"))
        for model in manifest:
            with (directory / model["name"]).open("rb") as source:
                if hashlib.file_digest(source, "sha256").hexdigest() != model["sha256"]:
                    raise RuntimeError("Invalid model artifact")
        self.detector = cv2.FaceDetectorYN.create(str(directory / "face_detection_yunet_2023mar.onnx"), "", (640, 640), 0.9, 0.3, 20)
        self.recognizer = cv2.FaceRecognizerSF.create(str(directory / "face_recognition_sface_2021dec.onnx"), "")
        self.pad_models = [(cv2.dnn.readNetFromONNX(str(directory / name)), scale) for name, scale in (
            ("2.7_80x80_MiniFASNetV2.onnx", 2.7), ("4_0_0_80x80_MiniFASNetV1SE.onnx", 4.0))]
        cv2.setNumThreads(2)
        self.match_threshold = float(os.getenv("FACE_MATCH_THRESHOLD", "0.50"))
        self.pad_threshold = float(os.getenv("FACE_PAD_THRESHOLD", "0.90"))
        if not 0.40 <= self.match_threshold <= 0.99 or not 0.80 <= self.pad_threshold <= 0.999:
            raise RuntimeError("Invalid verification thresholds")

    def face(self, frame, reference=False):
        height, width = frame.shape[:2]
        if min(height, width) < 80:
            raise VerificationError("FACE_QUALITY_INVALID")
        ratio = min(640 / max(height, width), 1.0)
        frame = cv2.resize(frame, (round(width * ratio), round(height * ratio)))
        self.detector.setInputSize((frame.shape[1], frame.shape[0]))
        _, boxes = self.detector.detect(frame)
        if boxes is None or len(boxes) != 1:
            raise VerificationError("REFERENCE_INVALID" if reference else "FACE_COUNT_INVALID")
        box = boxes[0]
        x, y, w, h = (int(value) for value in box[:4])
        if w < 70 or h < 70 or x < 0 or y < 0 or x+w >= frame.shape[1] or y+h >= frame.shape[0]:
            raise VerificationError("FACE_QUALITY_INVALID")
        crop = frame[y:y+h, x:x+w]
        gray = cv2.cvtColor(crop, cv2.COLOR_BGR2GRAY)
        if cv2.Laplacian(gray, cv2.CV_64F).var() < 35 or not 35 <= float(gray.mean()) <= 220:
            raise VerificationError("FACE_QUALITY_INVALID")
        aligned = self.recognizer.alignCrop(frame, box)
        feature = self.recognizer.feature(aligned).flatten()
        feature = feature / max(float(np.linalg.norm(feature)), 1e-8)
        return frame, box, feature

    def pad(self, image, box):
        x, y, w, h = [float(value) for value in box[:4]]
        image_h, image_w = image.shape[:2]
        probabilities = []
        for model, scale in self.pad_models:
            scale = min(scale, (image_w - 1) / w, (image_h - 1) / h)
            crop_w, crop_h = w * scale, h * scale
            left = min(max(x + w/2 - crop_w/2, 0), image_w - crop_w - 1)
            top = min(max(y + h/2 - crop_h/2, 0), image_h - crop_h - 1)
            crop = image[int(top):int(top+crop_h)+1, int(left):int(left+crop_w)+1]
            face = cv2.resize(crop, (80, 80)).astype(np.float32).transpose(2, 0, 1)[None]
            model.setInput(face)
            logits = model.forward().reshape(-1)
            if logits.size != 3 or not np.isfinite(logits).all():
                raise VerificationError("FACE_QUALITY_INVALID")
            scores = np.exp(logits - logits.max())
            probabilities.append(float(scores[1] / scores.sum()))
        return min(probabilities)

    def verify(self, video_path, reference_bytes, motion):
        try:
            reference = cv2.imdecode(np.frombuffer(reference_bytes, np.uint8), cv2.IMREAD_COLOR)
            if reference is None:
                raise VerificationError("REFERENCE_INVALID")
            _, _, reference_feature = self.face(reference, reference=True)
        except cv2.error:
            raise VerificationError("REFERENCE_INVALID") from None
        capture = cv2.VideoCapture(str(video_path))
        try:
            fps = capture.get(cv2.CAP_PROP_FPS)
            width, height = capture.get(cv2.CAP_PROP_FRAME_WIDTH), capture.get(cv2.CAP_PROP_FRAME_HEIGHT)
            if not capture.isOpened() or not 15 <= fps <= 65 or width * height > 1920 * 1080 or min(width, height) < 360:
                raise VerificationError("VIDEO_INVALID")
            similarities, pad_scores, areas = [], [], []
            frames = 0
            stride = max(1, round(fps / 4))
            deadline = time.monotonic() + 35
            while True:
                ok, frame = capture.read()
                if not ok:
                    break
                frames += 1
                if frames > 480 or time.monotonic() > deadline:
                    raise VerificationError("VIDEO_INVALID")
                if frames % stride:
                    continue
                image, box, feature = self.face(frame)
                similarities.append(float(np.dot(reference_feature, feature)))
                pad_scores.append(self.pad(image, box))
                areas.append(float(box[2] * box[3] / (image.shape[0] * image.shape[1])))
            if not 4.5 <= frames / fps <= 8.0:
                raise VerificationError("VIDEO_DURATION_INVALID")
            return evaluate_scores(similarities, pad_scores, areas, motion, self.match_threshold, self.pad_threshold)
        except cv2.error:
            raise VerificationError("VIDEO_INVALID") from None
        finally:
            capture.release()
