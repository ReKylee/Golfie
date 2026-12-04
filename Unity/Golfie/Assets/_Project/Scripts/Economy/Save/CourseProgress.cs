using Golfie.Courses;
using Golfie.Economy;

namespace Golfie.Save
{
    public readonly struct CourseProgress
    {
        internal CourseProgress(Course course, int bestStars)
        {
            Course = course;
            BestStars = bestStars;
        }

        public Course Course { get; }
        public int BestStars { get; }
        public bool Completed => BestStars > 0;

        public bool CanPlay(bool previousCompleted) => Completed || previousCompleted;

        // Sticker ownership lives in the album, including stickers earned on replays.
        public StickerSet CollectedStickers(StickerSet album) => new(album.Bits & Course.AvailableStickerBits);
    }
}
