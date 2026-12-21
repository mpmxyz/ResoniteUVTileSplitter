using Elements.Core;

namespace ResoniteUVTileSplitter.UVSplitting;

/// <summary>
/// This class contains the core algorithms used to cut UV triangles into tiles.
/// </summary>
internal static class Algorithm {
	/// <summary>
	/// This method will split a given triangle into triangles conforming to a UV tile grid.
	/// </summary>
	/// <param name="initial">initial triangle to be split</param>
	/// <param name="tiles">All combinations of UV tile and triangles will be added to this collection.</param>
	internal static void SplitIntoTiles(MixedUVTriangle initial, ICollection<(UVTileKey, MixedUVTriangle)> tiles) {
		SplitIntoTiles(initial, tiles, [], [], [], []);
	}

	/// <summary>
	/// This method will split a given triangle into triangles conforming to a UV tile grid.
	/// </summary>
	/// <param name="initial">initial triangle to be split</param>
	/// <param name="tiles">All combinations of UV tile and triangles will be added to this collection.</param>
	/// <param name="halfCutU">This parameter only exists to avoid memory allocations by object reuse. (internally used list of triangles, undefined state after call)</param>
	/// <param name="fullCutU">This parameter only exists to avoid memory allocations by object reuse. (internally used list of triangles, undefined state after call)</param>
	/// <param name="halfCutV">This parameter only exists to avoid memory allocations by object reuse. (internally used list of triangles, undefined state after call)</param>
	/// <param name="fullCutV">This parameter only exists to avoid memory allocations by object reuse. (internally used list of triangles, undefined state after call)</param>
	internal static void SplitIntoTiles(
		MixedUVTriangle initial,
		ICollection<(UVTileKey, MixedUVTriangle)> tiles,
		List<MixedUVTriangle> halfCutU,
		List<MixedUVTriangle> fullCutU,
		List<MixedUVTriangle> halfCutV,
		List<MixedUVTriangle> fullCutV) {
		// split by U, each result is split by V (only executes the splits that are required)
		//TODO: check for stack allocated alternative to CutUV lists
		if (ResoniteUVTileSplitter.IsDebugEnabled()) {
			ResoniteUVTileSplitter.Debug($"SplitIntoTiles {initial}, {tiles.Count}");
		}

		//processes a single tile of triangles
		void ProcessUVTile(UVTileKey tile, List<MixedUVTriangle> triangles) {
			if (ResoniteUVTileSplitter.IsDebugEnabled()) {
				ResoniteUVTileSplitter.Debug($"ProcessUVTile {tile.U}, {tile.V}, {triangles.Count}");
			}
			foreach(MixedUVTriangle triangle in triangles) {
				tiles.Add((tile, triangle));
			}
		}

		//processes a whole column of triangles within the same range of u coordinates
		//splits it into UV tiles
		void ProcessUColumn(int uIndex, List<MixedUVTriangle> uSlice) {
			if (ResoniteUVTileSplitter.IsDebugEnabled()) {
				ResoniteUVTileSplitter.Debug($"ProcessUColumn {uIndex}, {uSlice.Count}");
			}
			foreach (MixedUVTriangle sliceTriangle in uSlice) {
				VRange vRange = sliceTriangle.VRange;
				if (vRange.HasBoundaries) {
					foreach (VSegment vPiece in vRange.Segments) {
						halfCutV.Clear();
						fullCutV.Clear();
						Cut(sliceTriangle, vPiece.LowerVBoundary, halfCutV);
						foreach (MixedUVTriangle triangle in halfCutV) {
							Cut(triangle, vPiece.UpperVBoundary, fullCutV);
						}
						ProcessUVTile(new UVTileKey(uIndex, vPiece.Index), fullCutV);
					}
				} else {
					//literal shortCUT when triangle is fully within a tile -> optimized more common case
					fullCutV.Clear();
					fullCutV.Add(sliceTriangle);
					ProcessUVTile(new UVTileKey(uIndex, vRange.Min), fullCutV);
				}
			}
		}

		//splits the triangle into U columns
		URange uRange = initial.URange;
		if (uRange.HasBoundaries){
			foreach (USegment uPiece in uRange.Segments) {
				if (ResoniteUVTileSplitter.IsDebugEnabled()) {
					ResoniteUVTileSplitter.Debug($"uPiece {uPiece.Index}");
				}
				halfCutU.Clear();
				fullCutU.Clear();
				Cut(initial, uPiece.LowerUBoundary, halfCutU);
				foreach (MixedUVTriangle triangle in halfCutU) {
					Cut(triangle, uPiece.UpperUBoundary, fullCutU);
				}
				ProcessUColumn(uPiece.Index, fullCutU);
			}
		} else {
			//literal shortCUT when triangle is fully within a tile -> optimized more common case
			fullCutU.Clear();
			fullCutU.Add(initial);
			ProcessUColumn(uRange.Min, fullCutU);
		}
		if (ResoniteUVTileSplitter.IsDebugEnabled()) {
			ResoniteUVTileSplitter.Debug($"Exit SplitIntoTiles {initial}, {tiles.Count}");
		}
	}

	/// <summary>
	/// Intersects a triangle with a given half plane. (positive side)
	/// </summary>
	/// <param name="triangle">to be intersected</param>
	/// <param name="boundary">half-plane the triangle is intersected with</param>
	/// <param name="positiveHalves">collection that is appended to with triangles that are both part of the original triangle and the half-plane</param>
	internal static void Cut(MixedUVTriangle triangle, UVTileBoundary boundary, ICollection<MixedUVTriangle> positiveHalves) {
		var initialCount = positiveHalves.Count;
		if (ResoniteUVTileSplitter.IsDebugEnabled()) {
			ResoniteUVTileSplitter.Debug($"Cut {triangle}, {boundary}, {positiveHalves.Count}");
		}
		Cut(triangle, boundary.Origin, boundary.Normal, positiveHalves);
		if (ResoniteUVTileSplitter.IsDebugEnabled()) {
			ResoniteUVTileSplitter.Debug($"Exit Cut {triangle}, {boundary}, {positiveHalves.Count}");
			foreach (var outputTriangle in positiveHalves.Skip(initialCount)) {
				ResoniteUVTileSplitter.Debug($" {outputTriangle}");
			}
		}
	}

	/// <summary>
	/// Intersects a triangle with a given half plane. (positive side)
	/// </summary>
	/// <param name="triangle">to be intersected</param>
	/// <param name="offset">offset of the half-plane</param>
	/// <param name="normal">normal of the half-plane, points in the direction of the positive/"kept" side</param>
	/// <param name="positiveHalves">collection that is appended to with triangles that are both part of the original triangle and the half-plane</param>
	internal static void Cut(MixedUVTriangle triangle, float2 offset, float2 normal, ICollection<MixedUVTriangle> positiveHalves) {
		float Distance(MixedUV uv) {
			return MathX.Dot(uv.UV - offset, normal);
		}

		MixedUV Intersect(MixedUV a, MixedUV b) {
			//t=(o-a).n / (b-a).n
			//b * t + a * (1-t)
			float2 oa = offset - a.UV;
			float2 ba = b.UV - a.UV;
			float t = MathX.Dot(oa, normal) / MathX.Dot(ba, normal);
			return MixedUV.Lerp(a, b, t);
		}

		//rotate triangle until Distance(UV0) <= 0 and Distance(UV1) > 0
		//In other words, (UV0, UV1) should be part of the transition from the negative to the positive side.
		//If no such transition exists there will also not be a transition in opposite direction.
		//There can also be only one such transition at maximum.
		//The comments assume d_ = Distance(UV_).
		bool IsNotNormalized() {
			return Distance(triangle.UV1) <= 0 || Distance(triangle.UV0) > 0;
		}

		if (IsNotNormalized()) {
			triangle.RotateLeft(); //-> d0 <= 0
			if (IsNotNormalized()) {
				triangle.RotateLeft(); //-> d0 <= 0
				//if (d1 <= 0) will confirm if d1 > 0
			} //else: d1 > 0
		} //else: d1 > 0
		float d0 = Distance(triangle.UV0);
		float d1 = Distance(triangle.UV1);
		float d2 = Distance(triangle.UV2);
		if (IsNotNormalized()) {
			//third try: either whole triangle is dX <= 0 or it is dX > 0 -> only exists in one half
			if (d0 >= 0 && d1 >= 0 && d2 >= 0) { // dX >= 0
												 // The check cannot reuse above assumptions because they'd place dX=0 into the negative half.
												 // This also has the side effect of making the cut operation inclusive on both sides.
				positiveHalves.Add(triangle);
			} else { // dX <= 0
				//negativeHalves.Add(triangle);
			}
			return;
		} //else: d1 > 0 (!)

		if (d0 < 0) { //&& d1 > 0
					  // cut (UV0, UV1)
			var intersection01 = Intersect(triangle.UV0, triangle.UV1);
			if (d2 < 0) {
				//cut (UV1, UV2)
				var intersection12 = Intersect(triangle.UV1, triangle.UV2);
				// create negative(UV0, X01, UV2), negative(X01, X12, UV2), positive(X01, UV1, X12)
				//negativeHalves.Add(new UVTriangle(triangle.UV0, intersection01, triangle.UV2));
				//negativeHalves.Add(new UVTriangle(intersection01, intersection12, triangle.UV2));
				positiveHalves.Add(new MixedUVTriangle(intersection01, triangle.UV1, intersection12));
			} else if (d2 > 0) {
				//cut (UV2, UV0)
				var intersection20 = Intersect(triangle.UV2, triangle.UV0);
				// create negative(UV0, X01, X20), positive(X01, UV1, X20), positive(UV1, UV2, X20)
				//negativeHalves.Add(new UVTriangle(triangle.UV0, intersection01, intersection20));
				positiveHalves.Add(new MixedUVTriangle(intersection01, triangle.UV1, intersection20));
				positiveHalves.Add(new MixedUVTriangle(triangle.UV1, triangle.UV2, intersection20));
			} else { //d2 = 0
					 //UV2 is part of transition from positive to negative side.
					 // create negative(UV0, X01, UV2) and positive(X01, UV1, UV2)
				//negativeHalves.Add(new UVTriangle(triangle.UV0, intersection01, triangle.UV2));
				positiveHalves.Add(new MixedUVTriangle(intersection01, triangle.UV1, triangle.UV2));
			}
		} else { // d0 >= 0 && d1 > 0
				 // UV0 is the exact point of transition from negative to positive side.
			if (d2 < 0) {
				// cut (UV1, UV2)
				// create positive(UV0, UV1, X12) and negative(X12, UV2, UV0)
				var intersection12 = Intersect(triangle.UV1, triangle.UV2);
				positiveHalves.Add(new MixedUVTriangle(triangle.UV0, triangle.UV1, intersection12));
				//negativeHalves.Add(new UVTriangle(intersection12, triangle.UV2, triangle.UV0));
			} else { // d0 = 0 && d1 > 0 && d2 >= 0
					 // whole triangle has d>=0 -> only exists in positive half
				positiveHalves.Add(triangle);
			}
		}
	}
}
