using System;
using LitMotion;
using LitMotion.Adapters;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI
{
	/// <summary>
	///     Controls a sprite-free overlay with the Iris material. Prepare before animating.
	///     The caller owns motion cancellation and hides the overlay when input can resume.
	/// </summary>
	public sealed class IrisTransition : IDisposable
	{
		private static readonly int Radius = Shader.PropertyToID("_Radius");
		private static readonly int Feather = Shader.PropertyToID("_Feather");
		private static readonly int Circle = Shader.PropertyToID("_Circle");
		private readonly Image _image;
		private readonly Color _tint;
		private readonly Material _material;
		private readonly Material _original;
		private bool _opening;

		public IrisTransition(Image image)
		{
			_image = image;
			_tint = image.color;
			_original = image.material;
			_material = new Material(_original);
			image.material = _material;
		}

		public void Dispose()
		{
			if (_image && _image.material == _material)
				_image.material = _original;
			Object.Destroy(_material);
		}

		public void Prepare(bool opening)
		{
			_opening = opening;
			_image.transform.SetAsLastSibling();
			_material.SetFloat(Radius, 0f);
			_image.color = opening ? _tint : Color.clear;
			_image.gameObject.SetActive(true);
		}

		public MotionHandle Animate(RectTransform target, float duration)
		{
			Rect rect = _image.rectTransform.rect;
			Vector2 center = (Vector2)_image.rectTransform.InverseTransformPoint(target.position) - rect.min;
			_material.SetVector(Circle, new Vector4(center.x, center.y, rect.width, rect.height));
			float feather = Mathf.Max(0f, _original.GetFloat(Feather));
			_material.SetFloat(Feather, feather);
			float radius = 1.05f * rect.size.magnitude + feather;
			_image.color = _tint;
			MotionBuilder<float, NoOptions, FloatMotionAdapter> motion =
				_opening ? LMotion.Create(0f, radius, duration) : LMotion.Create(radius, 0f, duration);
			return motion.WithEase(Ease.InCubic)
						 .Bind(_material, static (value, material) => material.SetFloat(Radius, value));
		}
	}
}